using System.IO.Enumeration;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Filesystem;

// Enumerates configured Windows roots into read-only disc and audio observations for reconciliation.
public sealed class WindowsAudioFilesystemReader : IAudioFilesystemReader
{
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

    // Shares the approved parsers used to distinguish catalog folders and physical file numbers.
    public WindowsAudioFilesystemReader(
        AudioFolderNameParser folderNameParser,
        AudioTrackFileNameParser trackFileNameParser)
    {
        this.folderNameParser = folderNameParser;
        this.trackFileNameParser = trackFileNameParser;
    }

    // Moves filesystem enumeration off the caller's thread and passes progress through the scan contract.
    public Task<AudioLocationScanResult> ScanAsync(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null)
    {
        return Task.Run(() => Scan(root, request, cancellationToken, progress), cancellationToken);
    }

    // Collects candidate disc folders, assigns files to their nearest disc ancestor, and records ambiguity and scan failures.
    private AudioLocationScanResult Scan(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken,
        IProgress<AudioLocationScanProgress>? progress)
    {
        var startedAtUtc = DateTime.UtcNow;
        var issues = new List<AudioLocationScanIssue>();
        var rootPath = AudioStorageRootBinding.Normalize(root.RootPath);
        var exclusions = root.NestedSourcePaths
            .Where(path => AudioSourceTopology.IsInsideOrSame(path, rootPath)).ToArray();
        progress?.Report(new AudioLocationScanProgress(rootPath, 0, 0));

        try
        {
            if (!RootDirectoryExists(rootPath))
            {
                var parentPath = Path.GetDirectoryName(rootPath);
                if (root.LegacyFolderName is not null
                    && !string.IsNullOrWhiteSpace(parentPath) && Directory.Exists(parentPath))
                {
                    // A genre directory may legitimately be absent when that storage location
                    // currently contains no music in the configured category.
                    return Completed(root, startedAtUtc, true, [], [], issues);
                }

                issues.Add(new AudioLocationScanIssue(
                    AudioLocationScanIssue.MissingRootCode,
                    rootPath,
                    AudioLocationStatus.UnavailableRoot,
                    "The configured audio storage root is unavailable."));
                return Completed(root, startedAtUtc, false, [], [], issues);
            }

            var ambiguousDiscIndexes = new HashSet<int>();
            var ambiguousFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var selectedOnly = request.Scope == AudioLocationScanScope.Selected;
            var selectedDiscIndexes = request.SelectedDiscs
                .Select(disc => disc.DiscIndex)
                .ToHashSet();
            var candidates = new Dictionary<string, CandidateDisc>(StringComparer.OrdinalIgnoreCase);
            var includedFolderCount = 0;

            foreach (var directoryPath in Enumerate(rootPath, directories: true, exclusions))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var parseResult = folderNameParser.Parse(Path.GetFileName(directoryPath));

                if (parseResult.Status == AudioFolderIdentityParseStatus.Ambiguous)
                {
                    ambiguousDiscIndexes.UnionWith(parseResult.Candidates.Select(candidate => candidate.DiscIndex));
                    ambiguousFolders.Add(directoryPath);
                    issues.Add(new AudioLocationScanIssue(
                        "ambiguous-folder-identity",
                        directoryPath,
                        AudioLocationStatus.Ambiguous,
                        parseResult.Reason ?? "The folder identity is ambiguous."));
                    continue;
                }

                if (parseResult.Status != AudioFolderIdentityParseStatus.Parsed
                    || parseResult.Identity is null)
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
                var fullPath = Path.GetFullPath(directoryPath);
                candidates.Add(fullPath, new CandidateDisc(fullPath, observation));
                if (!selectedOnly || selectedDiscIndexes.Contains(identity.DiscIndex))
                {
                    includedFolderCount++;
                    progress?.Report(new AudioLocationScanProgress(directoryPath, includedFolderCount, AudioFilesFound: 0));
                }
            }

            // Seek selected folders by name across the root, then read FLACs only under those folders.
            // Keep unselected candidates so their files cannot be attributed to a selected ancestor.
            var includedFolders = selectedOnly
                ? candidates.Where(candidate => selectedDiscIndexes.Contains(candidate.Value.Observation.ObservedDiscIndex))
                    .ToDictionary(StringComparer.OrdinalIgnoreCase)
                : candidates;
            IEnumerable<string> fileSearchRoots = selectedOnly
                ? includedFolders.Keys.Where(folder => FindNearestCandidate(folder, rootPath, includedFolders) is null)
                : [rootPath];
            var audioFileLocations = new List<AudioFileLocationObservation>();
            var looseAudioFilePaths = new List<string>();
            foreach (var filePath in fileSearchRoots.SelectMany(path => Enumerate(path, directories: false, exclusions)))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var candidate = FindNearestCandidate(filePath, rootPath, candidates, ambiguousFolders);
                if (candidate is null)
                {
                    if (!selectedOnly)
                    {
                        looseAudioFilePaths.Add(NormalizeRelativePath(Path.GetRelativePath(rootPath, filePath)));
                        progress?.Report(new AudioLocationScanProgress(
                            filePath, includedFolderCount, audioFileLocations.Count + looseAudioFilePaths.Count));
                    }
                    continue;
                }

                if (!includedFolders.ContainsKey(candidate.FullPath))
                {
                    continue;
                }

                var hasPhysicalTrackIndex = trackFileNameParser.TryParseTrackIndex(
                    Path.GetFileName(filePath),
                    out var physicalTrackIndex);
                audioFileLocations.Add(new AudioFileLocationObservation(
                    candidate.Observation,
                    NormalizeRelativePath(Path.GetRelativePath(candidate.FullPath, filePath)),
                    hasPhysicalTrackIndex ? physicalTrackIndex : null,
                    AudioLocationStatus.Known,
                    LastSeenUtc: startedAtUtc,
                    LastVerifiedUtc: startedAtUtc));
                progress?.Report(new AudioLocationScanProgress(
                    filePath,
                    includedFolderCount,
                    audioFileLocations.Count + looseAudioFilePaths.Count));
            }

            return Completed(
                root,
                startedAtUtc,
                true,
                includedFolders.Values.Select(candidate => candidate.Observation).ToArray(),
                audioFileLocations,
                issues) with
            {
                AmbiguousDiscIndexes = ambiguousDiscIndexes.ToArray(),
                LooseAudioFilePaths = looseAudioFilePaths
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            issues.Add(new AudioLocationScanIssue(
                "root-enumeration-failed",
                rootPath,
                AudioLocationStatus.UnavailableRoot,
                exception.Message));
            return Completed(root, startedAtUtc, false, [], [], issues);
        }
    }

    private static bool RootDirectoryExists(string path)
    {
        try
        {
            // Directory.Exists also returns false on access errors, which must invalidate the scan.
            return (File.GetAttributes(path) & FileAttributes.Directory) != 0;
        }
        catch (IOException exception) when (exception is DirectoryNotFoundException or FileNotFoundException)
        {
            return false;
        }
    }

    private static CandidateDisc? FindNearestCandidate(
        string path,
        string rootPath,
        IReadOnlyDictionary<string, CandidateDisc> candidates,
        IReadOnlySet<string>? ambiguousFolders = null)
    {
        var directoryPath = Path.GetDirectoryName(path);

        while (!string.IsNullOrWhiteSpace(directoryPath)
               && IsSameOrDescendant(directoryPath, rootPath))
        {
            // An ambiguous inner folder must never donate its files to a numbered ancestor.
            if (ambiguousFolders?.Contains(directoryPath) == true)
            {
                break;
            }

            if (candidates.TryGetValue(directoryPath, out var candidate))
            {
                return candidate;
            }

            directoryPath = Path.GetDirectoryName(directoryPath);
        }

        return null;
    }

    // Keep the standard enumeration when no nested boundary can affect this scan.
    private static IEnumerable<string> Enumerate(string path, bool directories, string[] exclusions)
    {
        if (exclusions.Length == 0)
        {
            return directories ? Directory.EnumerateDirectories(path, "*", RecursiveEnumeration)
                : Directory.EnumerateFiles(path, "*.flac", RecursiveEnumeration);
        }

        return new FileSystemEnumerable<string>(path, (ref FileSystemEntry entry) => entry.ToFullPath(), RecursiveEnumeration)
        {
            ShouldRecursePredicate = (ref FileSystemEntry entry) => !IsExcluded(entry.ToFullPath(), exclusions),
            ShouldIncludePredicate = (ref FileSystemEntry entry) => entry.IsDirectory == directories
                && (directories || Path.GetExtension(entry.FileName).Equals(".flac", StringComparison.OrdinalIgnoreCase))
                && !IsExcluded(entry.ToFullPath(), exclusions)
        };
    }

    private static bool IsExcluded(string path, string[] exclusions) =>
        exclusions.Any(excluded => AudioSourceTopology.IsInsideOrSame(path, excluded));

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
        AudioStorageRoot root,
        DateTime startedAtUtc,
        bool succeeded,
        IReadOnlyCollection<AudioDiscLocationObservation> discLocations,
        IReadOnlyCollection<AudioFileLocationObservation> audioFileLocations,
        IReadOnlyCollection<AudioLocationScanIssue> issues) =>
        new(
            root.Key,
            startedAtUtc,
            DateTime.UtcNow,
            succeeded,
            discLocations,
            audioFileLocations,
            issues)
        {
            ScannedRootPath = root.RootPath,
            GenreKey = root.GenreKey
        };

    // Pairs the physical folder with its parsed observation while assigning nested audio files.
    private sealed record CandidateDisc(
        string FullPath,
        AudioDiscLocationObservation Observation);
}
