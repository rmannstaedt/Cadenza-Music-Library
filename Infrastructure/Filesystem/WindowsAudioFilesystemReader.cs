using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Filesystem;

public sealed class WindowsAudioFilesystemReader : IAudioFilesystemReader
{
    private static readonly string IncomingRoot = Path.GetFullPath(@"F:\CD-RIP\-incoming-")
        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static readonly EnumerationOptions RecursiveEnumeration = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint,
        MatchCasing = MatchCasing.CaseInsensitive
    };

    private readonly AudioFolderNameParser folderNameParser;
    private readonly AudioTrackFileNameParser trackFileNameParser;

    public WindowsAudioFilesystemReader(
        AudioFolderNameParser folderNameParser,
        AudioTrackFileNameParser trackFileNameParser)
    {
        this.folderNameParser = folderNameParser;
        this.trackFileNameParser = trackFileNameParser;
    }

    public Task<AudioLocationScanResult> ScanAsync(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null)
    {
        return Task.Run(() => Scan(root, request, cancellationToken, progress), cancellationToken);
    }

    private AudioLocationScanResult Scan(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken,
        IProgress<AudioLocationScanProgress>? progress)
    {
        var startedAtUtc = DateTime.UtcNow;
        var issues = new List<AudioLocationScanIssue>();
        var rootPath = Path.GetFullPath(root.RootPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        progress?.Report(new AudioLocationScanProgress(rootPath, 0, 0));

        if (!Directory.Exists(rootPath))
        {
            issues.Add(new AudioLocationScanIssue(
                "unavailable-root",
                rootPath,
                AudioLocationStatus.UnavailableRoot,
                "The configured audio storage root is unavailable."));
            return Completed(root.Key, startedAtUtc, false, [], [], issues);
        }

        if (IsIncomingPath(rootPath))
        {
            issues.Add(new AudioLocationScanIssue(
                "excluded-root",
                rootPath,
                AudioLocationStatus.Excluded,
                @"F:\CD-RIP\-incoming- and its descendants are excluded."));
            return Completed(root.Key, startedAtUtc, true, [], [], issues);
        }

        try
        {
            var selectedDiscIndexes = request.SelectedTracks
                .Select(track => track.DiscIndex)
                .ToHashSet();
            var selectedTrackKeys = request.SelectedTracks
                .Select(track => (track.DiscIndex, track.TrackIndex))
                .ToHashSet();
            var candidates = new Dictionary<string, CandidateDisc>(StringComparer.OrdinalIgnoreCase);

            foreach (var directoryPath in Directory.EnumerateDirectories(
                         rootPath,
                         "*",
                         RecursiveEnumeration))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (IsIncomingPath(directoryPath))
                {
                    continue;
                }

                var parseResult = folderNameParser.Parse(
                    Path.GetFileName(directoryPath),
                    allowLegacyParenthetical: ContainsMusicalAndPlaysComponent(directoryPath));

                if (parseResult.Status == AudioFolderIdentityParseStatus.Ambiguous)
                {
                    issues.Add(new AudioLocationScanIssue(
                        "ambiguous-folder-identity",
                        directoryPath,
                        AudioLocationStatus.Ambiguous,
                        parseResult.Reason ?? "The folder identity is ambiguous."));
                    continue;
                }

                if (parseResult.Status != AudioFolderIdentityParseStatus.Parsed
                    || parseResult.Identity is null
                    || (request.Scope == AudioLocationScanScope.Selected
                        && !selectedDiscIndexes.Contains(parseResult.Identity.DiscIndex)))
                {
                    continue;
                }

                var identity = parseResult.Identity;
                var observation = new AudioDiscLocationObservation(
                    root.Key,
                    NormalizeRelativePath(Path.GetRelativePath(rootPath, directoryPath)),
                    identity.DiscIndex,
                    identity.SegmentSuffix,
                    identity.Format,
                    AudioLocationStatus.Known,
                    CatalogDiscId: null,
                    LastSeenUtc: startedAtUtc,
                    LastVerifiedUtc: startedAtUtc);
                candidates.Add(
                    Path.GetFullPath(directoryPath),
                    new CandidateDisc(Path.GetFullPath(directoryPath), observation));
                progress?.Report(new AudioLocationScanProgress(
                    directoryPath,
                    candidates.Count,
                    TrackLocationsFound: 0));
            }

            var trackLocations = new List<AudioTrackLocationObservation>();
            foreach (var filePath in Directory.EnumerateFiles(rootPath, "*.flac", RecursiveEnumeration))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (IsIncomingPath(filePath)
                    || !trackFileNameParser.TryParseTrackIndex(Path.GetFileName(filePath), out var trackIndex))
                {
                    continue;
                }

                var candidate = FindNearestCandidate(filePath, rootPath, candidates);
                if (candidate is null
                    || (request.Scope == AudioLocationScanScope.Selected
                        && !selectedTrackKeys.Contains((candidate.Observation.ObservedDiscIndex, trackIndex))))
                {
                    continue;
                }

                trackLocations.Add(new AudioTrackLocationObservation(
                    candidate.Observation,
                    NormalizeRelativePath(Path.GetRelativePath(candidate.FullPath, filePath)),
                    trackIndex,
                    AudioLocationStatus.Known,
                    CatalogTrackId: null,
                    IsPreferred: false,
                    LastSeenUtc: startedAtUtc,
                    LastVerifiedUtc: startedAtUtc));
                progress?.Report(new AudioLocationScanProgress(
                    filePath,
                    candidates.Count,
                    trackLocations.Count));
            }

            MarkAmbiguousTrackMatches(trackLocations, issues);
            return Completed(
                root.Key,
                startedAtUtc,
                true,
                candidates.Values.Select(candidate => candidate.Observation).ToArray(),
                trackLocations,
                issues);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            issues.Add(new AudioLocationScanIssue(
                "root-enumeration-failed",
                rootPath,
                AudioLocationStatus.UnavailableRoot,
                exception.Message));
            return Completed(root.Key, startedAtUtc, false, [], [], issues);
        }
    }

    private static CandidateDisc? FindNearestCandidate(
        string filePath,
        string rootPath,
        IReadOnlyDictionary<string, CandidateDisc> candidates)
    {
        var directoryPath = Path.GetDirectoryName(filePath);

        while (!string.IsNullOrWhiteSpace(directoryPath)
               && IsSameOrDescendant(directoryPath, rootPath))
        {
            if (candidates.TryGetValue(Path.GetFullPath(directoryPath), out var candidate))
            {
                return candidate;
            }

            directoryPath = Path.GetDirectoryName(directoryPath);
        }

        return null;
    }

    private static void MarkAmbiguousTrackMatches(
        IList<AudioTrackLocationObservation> locations,
        ICollection<AudioLocationScanIssue> issues)
    {
        var ambiguousGroups = locations
            .Select((location, index) => (location, index))
            .GroupBy(item => new
            {
                item.location.DiscLocation.RootKey,
                item.location.DiscLocation.RelativeFolderPath,
                item.location.ObservedTrackIndex
            })
            .Where(group => group.Count() > 1)
            .ToArray();

        foreach (var group in ambiguousGroups)
        {
            foreach (var item in group)
            {
                locations[item.index] = item.location with { Status = AudioLocationStatus.Ambiguous };
            }

            issues.Add(new AudioLocationScanIssue(
                "ambiguous-track-index",
                group.Key.RelativeFolderPath,
                AudioLocationStatus.Ambiguous,
                $"Several FLAC files begin with track index {group.Key.ObservedTrackIndex}."));
        }
    }

    private static bool ContainsMusicalAndPlaysComponent(string path)
    {
        return path.Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries)
            .Contains("MUSICAL & PLAYS", StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsIncomingPath(string path) =>
        IsSameOrDescendant(Path.GetFullPath(path), IncomingRoot);

    private static bool IsSameOrDescendant(string candidatePath, string parentPath)
    {
        var normalizedCandidate = Path.GetFullPath(candidatePath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedParent = Path.GetFullPath(parentPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return string.Equals(normalizedCandidate, normalizedParent, StringComparison.OrdinalIgnoreCase)
            || normalizedCandidate.StartsWith(
                normalizedParent + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeRelativePath(string path) =>
        path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);

    private static AudioLocationScanResult Completed(
        string rootKey,
        DateTime startedAtUtc,
        bool succeeded,
        IReadOnlyCollection<AudioDiscLocationObservation> discLocations,
        IReadOnlyCollection<AudioTrackLocationObservation> trackLocations,
        IReadOnlyCollection<AudioLocationScanIssue> issues) =>
        new(
            rootKey,
            startedAtUtc,
            DateTime.UtcNow,
            succeeded,
            discLocations,
            trackLocations,
            issues);

    private sealed record CandidateDisc(
        string FullPath,
        AudioDiscLocationObservation Observation);
}
