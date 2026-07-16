using System.IO;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Presentation.Services;

public sealed record AudioDiscLocationDisplayItem(
    string Path,
    AudioLocationStatus Status);

public sealed record AudioDiscLocationDisplay(
    string DiscFilePaths,
    string Status,
    IReadOnlyCollection<AudioDiscLocationDisplayItem> Locations)
{
    public static AudioDiscLocationDisplay Unknown(string status = "unknown") =>
        new("unknown", status, []);
}

public sealed record AudioLocationRefreshOutcome(
    int RootsScanned,
    int DiscLocationsFound,
    int AudioFilesFound,
    int IssueCount,
    IReadOnlyCollection<AudioLocationScanResult> Results);

public sealed class AudioLocationPresentationService
{
    private readonly IAudioLocationSnapshot snapshot;
    private readonly IAudioLocationScanService scanService;

    public AudioLocationPresentationService(
        IAudioLocationSnapshot snapshot,
        IAudioLocationScanService scanService)
    {
        this.snapshot = snapshot;
        this.scanService = scanService;
    }

    public AudioLocationSnapshotState Current => snapshot.Current;

    public event EventHandler? LocationsChanged;

    public async Task LoadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        await snapshot.RefreshAsync(cancellationToken);
        LocationsChanged?.Invoke(this, EventArgs.Empty);
    }

    public AudioDiscLocationDisplay ResolveDiscLocations(IReadOnlyCollection<int> discIds)
    {
        var distinctDiscIds = discIds.Distinct().ToArray();
        if (distinctDiscIds.Length == 0)
        {
            return AudioDiscLocationDisplay.Unknown();
        }

        if (distinctDiscIds.Length > 1)
        {
            return new AudioDiscLocationDisplay("multiple", "multiple", []);
        }

        var discLocations = snapshot.Current.DiscLocations
            .Where(location => location.CatalogDiscId == distinctDiscIds[0])
            .Select(location =>
            {
                var root = snapshot.Current.Roots.Single(candidate => string.Equals(
                    candidate.Key,
                    location.RootKey,
                    StringComparison.OrdinalIgnoreCase));
                return new
                {
                    RootPriority = root.PreferencePriority,
                    Path = Path.Combine(root.RootPath, location.RelativeFolderPath),
                    Status = StatusText(location.Status),
                    LocationStatus = location.Status
                };
            })
            .OrderBy(location => location.RootPriority)
            .ThenBy(location => location.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (discLocations.Length == 0)
        {
            return AudioDiscLocationDisplay.Unknown();
        }

        return new AudioDiscLocationDisplay(
            string.Join(Environment.NewLine, discLocations.Select(location => location.Path)),
            CommonValue(discLocations.Select(location => location.Status)),
            discLocations
                .Select(location => new AudioDiscLocationDisplayItem(location.Path, location.LocationStatus))
                .ToArray());
    }

    public async Task<AudioLocationRefreshOutcome> RefreshAsync(
        IReadOnlyCollection<AudioCatalogDiscIdentity> discs,
        IReadOnlyCollection<string>? rootKeys,
        AudioLocationScanScope scope,
        IProgress<AudioLocationScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var selectedDiscs = discs
            .DistinctBy(disc => disc.DiscId)
            .ToArray();
        var requestedRootKeys = rootKeys is null
            ? snapshot.Current.Roots.Select(root => root.Key).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : rootKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = new List<AudioLocationScanResult>();

        foreach (var root in snapshot.Current.Roots.Where(root => requestedRootKeys.Contains(root.Key)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await scanService.ScanAsync(
                new AudioLocationScanRequest(root.Key, scope, selectedDiscs),
                cancellationToken,
                progress));
        }

        var outcome = new AudioLocationRefreshOutcome(
            results.Count,
            results.Sum(result => result.DiscLocations.Count),
            results.Sum(result => result.AudioFileLocations.Count),
            results.Sum(result => result.Issues.Count),
            results);
        LocationsChanged?.Invoke(this, EventArgs.Empty);
        return outcome;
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
