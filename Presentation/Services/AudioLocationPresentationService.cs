using System.IO;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Presentation.Services;

public sealed record AudioLocationDisplayPair(
    string DiscFilePath,
    string TrackSubpath,
    string Status,
    bool HasConflict)
{
    public static AudioLocationDisplayPair Unknown(string status = "unknown") =>
        new("unknown", "unknown", status, false);
}

public sealed record AudioLocationRefreshOutcome(
    int RootsScanned,
    int DiscLocationsFound,
    int TrackLocationsFound,
    int IssueCount,
    IReadOnlyCollection<AudioLocationScanResult> Results);

public interface IAudioLocationPreferencePrompt
{
    Task<AudioTrackLocationObservation?> SelectPreferredAsync(
        AudioCatalogTrack track,
        IReadOnlyCollection<AudioTrackLocationObservation> candidates,
        CancellationToken cancellationToken = default);
}

public sealed class AudioLocationPresentationService
{
    private readonly IAudioLocationSnapshot snapshot;
    private readonly IAudioLocationScanService scanService;
    private readonly IAudioFileLocationRepository repository;
    private readonly IAudioLocationPreferencePrompt preferencePrompt;

    public AudioLocationPresentationService(
        IAudioLocationSnapshot snapshot,
        IAudioLocationScanService scanService,
        IAudioFileLocationRepository repository,
        IAudioLocationPreferencePrompt preferencePrompt)
    {
        this.snapshot = snapshot;
        this.scanService = scanService;
        this.repository = repository;
        this.preferencePrompt = preferencePrompt;
    }

    public AudioLocationSnapshotState Current => snapshot.Current;

    public event EventHandler? LocationsChanged;

    public AudioLocationDisplayPair ResolveDisplayPair(
        IReadOnlyCollection<int> trackIds,
        AudioTrackLocationObservation? occurrenceContext = null)
    {
        if (trackIds.Count == 0)
        {
            return AudioLocationDisplayPair.Unknown();
        }

        var pairs = trackIds
            .Distinct()
            .Select(trackId => ResolveSingleDisplayPair(trackId, occurrenceContext))
            .ToArray();

        if (pairs.Length == 1)
        {
            return pairs[0];
        }

        return new AudioLocationDisplayPair(
            CommonValue(pairs.Select(pair => pair.DiscFilePath)),
            CommonValue(pairs.Select(pair => pair.TrackSubpath)),
            CommonValue(pairs.Select(pair => pair.Status)),
            pairs.Any(pair => pair.HasConflict));
    }

    public async Task<AudioLocationRefreshOutcome> RefreshAsync(
        IReadOnlyCollection<AudioCatalogTrack> tracks,
        IReadOnlyCollection<string>? rootKeys,
        AudioLocationScanScope scope,
        IProgress<AudioLocationScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var selectedTracks = tracks
            .DistinctBy(track => track.TrackId)
            .Select(track => new AudioCatalogTrackIdentity(
                track.DiscId,
                track.DiscIndex,
                track.TrackId,
                track.TrackIndex))
            .ToArray();
        var requestedRootKeys = rootKeys is null
            ? snapshot.Current.Roots.Select(root => root.Key).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : rootKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = new List<AudioLocationScanResult>();

        foreach (var root in snapshot.Current.Roots.Where(root => requestedRootKeys.Contains(root.Key)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await scanService.ScanAsync(
                new AudioLocationScanRequest(root.Key, scope, selectedTracks),
                cancellationToken,
                progress));
        }

        await ResolveEqualPriorityChoicesAsync(tracks, cancellationToken);
        var outcome = new AudioLocationRefreshOutcome(
            results.Count,
            results.Sum(result => result.DiscLocations.Count),
            results.Sum(result => result.TrackLocations.Count),
            results.Sum(result => result.Issues.Count),
            results);
        LocationsChanged?.Invoke(this, EventArgs.Empty);
        return outcome;
    }

    private AudioLocationDisplayPair ResolveSingleDisplayPair(
        int trackId,
        AudioTrackLocationObservation? occurrenceContext)
    {
        var locations = snapshot.Current.TrackLocations
            .Where(location => location.CatalogTrackId == trackId)
            .ToArray();
        var selected = occurrenceContext is not null && occurrenceContext.CatalogTrackId == trackId
            ? occurrenceContext
            : locations.SingleOrDefault(location => location.IsPreferred);

        if (selected is null)
        {
            var lastKnownStatus = locations.Any(location =>
                location.Status is AudioLocationStatus.Stale or AudioLocationStatus.Missing)
                ? "stale"
                : "unknown";
            return AudioLocationDisplayPair.Unknown(lastKnownStatus);
        }

        var root = snapshot.Current.Roots.Single(candidate =>
            string.Equals(candidate.Key, selected.DiscLocation.RootKey, StringComparison.OrdinalIgnoreCase));
        var discPath = Path.Combine(root.RootPath, selected.DiscLocation.RelativeFolderPath);
        var hasConflict = locations.Count(location =>
            location.Status is AudioLocationStatus.Known or AudioLocationStatus.Conflict) > 1;
        return new AudioLocationDisplayPair(
            discPath,
            selected.RelativeFilePath,
            StatusText(selected.Status),
            hasConflict);
    }

    private async Task ResolveEqualPriorityChoicesAsync(
        IReadOnlyCollection<AudioCatalogTrack> tracks,
        CancellationToken cancellationToken)
    {
        var changed = false;

        foreach (var track in tracks.DistinctBy(track => track.TrackId))
        {
            var candidates = snapshot.Current.TrackLocations
                .Where(location =>
                    location.CatalogTrackId == track.TrackId
                    && location.Status is AudioLocationStatus.Known or AudioLocationStatus.Conflict)
                .ToArray();

            if (candidates.Length < 2 || candidates.Any(candidate => candidate.IsPreferred))
            {
                continue;
            }

            var priorities = snapshot.Current.Roots.ToDictionary(
                root => root.Key,
                root => root.PreferencePriority,
                StringComparer.OrdinalIgnoreCase);
            var bestPriority = candidates.Min(candidate => priorities[candidate.DiscLocation.RootKey]);
            var bestCandidates = candidates
                .Where(candidate => priorities[candidate.DiscLocation.RootKey] == bestPriority)
                .ToArray();

            if (bestCandidates.Length < 2)
            {
                continue;
            }

            var selected = await preferencePrompt.SelectPreferredAsync(
                track,
                bestCandidates,
                cancellationToken);
            if (selected is null)
            {
                continue;
            }

            await repository.SetPreferredTrackLocationAsync(
                track.TrackId,
                selected.DiscLocation.RootKey,
                selected.DiscLocation.RelativeFolderPath,
                selected.RelativeFilePath,
                cancellationToken);
            changed = true;
        }

        if (changed)
        {
            await snapshot.RefreshAsync(cancellationToken);
        }
    }

    private static string CommonValue(IEnumerable<string> values)
    {
        var distinct = values.Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
        return distinct.Length == 1 ? distinct[0] : "multiple";
    }

    private static string StatusText(AudioLocationStatus status) => status switch
    {
        AudioLocationStatus.UnavailableRoot => "unavailable root",
        _ => status.ToString().ToLowerInvariant()
    };
}
