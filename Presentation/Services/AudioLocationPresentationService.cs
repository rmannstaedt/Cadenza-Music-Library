using System.IO;
using System.Windows.Threading;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Services;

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
    private readonly IAudioLocationMaintenanceService? maintenanceService;
    private readonly IAudioLocationScanBatchGate batchGate;
    private readonly IAudioLocationStartupScanService? startupScanService;
    private readonly SynchronizationContext? synchronizationContext;
    private readonly Dispatcher? dispatcher;
    private int startupScanNotificationPending;
    private long changeVersion;

    public AudioLocationPresentationService(
        IAudioLocationSnapshot snapshot,
        IAudioLocationScanService scanService,
        IAudioLocationMaintenanceService? maintenanceService = null,
        IAudioLocationScanBatchGate? batchGate = null,
        IAudioLocationStartupScanService? startupScanService = null)
    {
        this.snapshot = snapshot;
        this.scanService = scanService;
        this.maintenanceService = maintenanceService;
        this.batchGate = batchGate ?? new AudioLocationScanBatchGate();
        this.startupScanService = startupScanService;
        synchronizationContext = SynchronizationContext.Current;
        dispatcher = synchronizationContext is DispatcherSynchronizationContext
            ? Dispatcher.CurrentDispatcher
            : null;
        if (startupScanService is not null)
        {
            startupScanService.StateChanged += HandleStartupScanStateChanged;
        }
    }

    public AudioLocationSnapshotState Current => snapshot.Current;
    public long ChangeVersion => Interlocked.Read(ref changeVersion);
    public AudioLocationStartupScanState StartupScanState =>
        startupScanService?.Current ?? AudioLocationStartupScanState.NotStarted;

    public event EventHandler? LocationsChanged;
    public event EventHandler? StartupScanStateChanged;

    public async Task LoadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        await snapshot.RefreshAsync(cancellationToken);
        RaiseLocationsChanged();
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
        if (StartupScanState.IsRunning)
        {
            throw new InvalidOperationException(
                "Filepaths cannot be refreshed while the startup scan is in progress.");
        }

        var selectedDiscs = discs
            .DistinctBy(disc => disc.DiscId)
            .ToArray();
        var requestedRootKeys = rootKeys is null
            ? snapshot.Current.Roots.Select(root => root.Key).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : rootKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = await batchGate.RunAsync(
            async token =>
            {
                var batchResults = new List<AudioLocationScanResult>();
                foreach (var root in snapshot.Current.Roots.Where(root => requestedRootKeys.Contains(root.Key)))
                {
                    token.ThrowIfCancellationRequested();
                    batchResults.Add(await scanService.ScanAsync(
                        new AudioLocationScanRequest(root.Key, scope, selectedDiscs),
                        token,
                        progress));
                }

                return batchResults;
            },
            cancellationToken);

        var outcome = new AudioLocationRefreshOutcome(
            results.Count,
            results.Sum(result => result.DiscLocations.Count),
            results.Sum(result => result.AudioFileLocations.Count),
            results.Sum(result => result.Issues.Count),
            results);
        RaiseLocationsChanged();
        return outcome;
    }

    private void HandleStartupScanStateChanged(object? sender, EventArgs e)
    {
        var state = StartupScanState;
        RaiseStartupScanStateChanged();
        if (!state.IsRunning)
        {
            RaiseLocationsChanged();
        }
    }

    public async Task<AudioLocationForgetOperationResult> ForgetAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default)
    {
        if (maintenanceService is null)
        {
            throw new InvalidOperationException("Audio-location maintenance is unavailable.");
        }

        var result = await maintenanceService.ForgetAsync(targets, cancellationToken);
        if (result.SnapshotPublished)
        {
            RaiseLocationsChanged();
        }

        return result;
    }

    private void RaiseLocationsChanged()
    {
        Interlocked.Increment(ref changeVersion);
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(() => LocationsChanged?.Invoke(this, EventArgs.Empty)));
            return;
        }

        if (synchronizationContext is not null
            && SynchronizationContext.Current != synchronizationContext)
        {
            synchronizationContext.Post(
                _ => LocationsChanged?.Invoke(this, EventArgs.Empty),
                null);
            return;
        }

        LocationsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseStartupScanStateChanged()
    {
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            if (Interlocked.Exchange(ref startupScanNotificationPending, 1) == 0)
            {
                dispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(() =>
                    {
                        Interlocked.Exchange(ref startupScanNotificationPending, 0);
                        StartupScanStateChanged?.Invoke(this, EventArgs.Empty);
                    }));
            }

            return;
        }

        if (synchronizationContext is not null
            && SynchronizationContext.Current != synchronizationContext)
        {
            synchronizationContext.Post(
                _ => StartupScanStateChanged?.Invoke(this, EventArgs.Empty),
                null);
            return;
        }

        StartupScanStateChanged?.Invoke(this, EventArgs.Empty);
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
