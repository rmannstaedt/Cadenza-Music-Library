using System.IO;
using System.Windows.Threading;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;

namespace Cadenza.Presentation.Services;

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
    IReadOnlyCollection<AudioLocationScanResult> Results,
    string? PublicationWarning = null,
    string? Interruption = null);

public sealed class AudioLocationPresentationService
{
    private readonly IAudioLocationSnapshot snapshot;
    private readonly IAudioLocationScanService scanService;
    private readonly IAudioLocationMaintenanceService? maintenanceService;
    private readonly IAudioLocationScanBatchGate batchGate;
    private readonly IAudioLocationStartupScanService? startupScanService;
    private readonly IAudioFolderTransformationExecutionService? transformationService;
    private readonly IAudioLocationSnapshotPublisher snapshotPublisher;
    private readonly AudioIntakeSnapshot? intakeSnapshot;
    private readonly SynchronizationContext? synchronizationContext;
    private readonly Dispatcher? dispatcher;
    private int startupScanNotificationPending;
    private long deliveredVersion;

    public AudioLocationPresentationService(
        IAudioLocationSnapshot snapshot,
        IAudioLocationScanService scanService,
        IAudioLocationMaintenanceService? maintenanceService = null,
        IAudioLocationScanBatchGate? batchGate = null,
        IAudioLocationStartupScanService? startupScanService = null,
        IAudioFolderTransformationExecutionService? transformationService = null,
        IAudioLocationSnapshotPublisher? snapshotPublisher = null,
        AudioIntakeSnapshot? intakeSnapshot = null)
    {
        this.snapshot = snapshot;
        this.scanService = scanService;
        this.maintenanceService = maintenanceService;
        this.batchGate = batchGate ?? new AudioLocationScanBatchGate();
        this.startupScanService = startupScanService;
        this.transformationService = transformationService;
        this.snapshotPublisher = snapshotPublisher ?? new AudioLocationSnapshotPublisher(snapshot);
        this.intakeSnapshot = intakeSnapshot;
        synchronizationContext = SynchronizationContext.Current;
        dispatcher = synchronizationContext is DispatcherSynchronizationContext
            ? Dispatcher.CurrentDispatcher
            : null;
        if (startupScanService is not null)
        {
            startupScanService.StateChanged += HandleStartupScanStateChanged;
        }

        snapshot.Published += HandleSnapshotPublished;
    }

    public AudioLocationSnapshotState Current => snapshot.Current;
    public AudioIntakeState Intake => intakeSnapshot?.Current ?? AudioIntakeState.NotScanned;
    public IReadOnlyCollection<AudioFolderRecoveryIssue> PendingFolderRecovery { get; private set; } = [];
    public long ChangeVersion => snapshot.Current.Version;
    public AudioLocationStartupScanState StartupScanState =>
        startupScanService?.Current ?? AudioLocationStartupScanState.NotStarted;

    public event EventHandler? LocationsChanged;
    public event EventHandler? StartupScanStateChanged;
    public event EventHandler? IntakeChanged
    {
        add
        {
            if (intakeSnapshot is not null)
            {
                intakeSnapshot.Published += value;
            }
        }
        remove
        {
            if (intakeSnapshot is not null)
            {
                intakeSnapshot.Published -= value;
            }
        }
    }

    public Task RefreshIntakeAsync(CancellationToken cancellationToken) =>
        intakeSnapshot?.RefreshAsync(cancellationToken) ?? Task.CompletedTask;

    public async Task LoadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        await RefreshRecoveryIssuesAsync(cancellationToken);
        await snapshot.RefreshAsync(cancellationToken);
    }

    public async Task RefreshRecoveryIssuesAsync(CancellationToken cancellationToken = default)
    {
        if (transformationService is not null)
        {
            PendingFolderRecovery = await transformationService.ReadRecoveryIssuesAsync(cancellationToken);
        }
    }

    public async Task<string?> RetryFolderRecoveryAsync(CancellationToken cancellationToken = default)
    {
        if (transformationService is null)
        {
            throw new InvalidOperationException("Folder recovery is unavailable.");
        }

        var results = await transformationService.RecoverIncompleteAsync(cancellationToken);
        await RefreshRecoveryIssuesAsync(cancellationToken);
        return results.Select(result => result.SnapshotWarning).FirstOrDefault(warning => warning is not null);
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

        var state = snapshot.Current;
        var discLocations = state.DiscLocations
            .Where(location => location.CatalogDiscId == distinctDiscIds[0])
            .Select(location =>
            {
                var root = state.Roots.Single(candidate => string.Equals(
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
                string? interruption = null;
                try
                {
                    foreach (var root in snapshot.Current.Roots.Where(root => requestedRootKeys.Contains(root.Key)))
                    {
                        token.ThrowIfCancellationRequested();
                        batchResults.Add(await scanService.ScanAsync(
                            new AudioLocationScanRequest(root.Key, scope, selectedDiscs),
                            token, progress, AudioLocationSnapshotRefreshMode.Deferred));
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested && batchResults.Count > 0)
                {
                    interruption = "The refresh was cancelled after some roots were reconciled.";
                }
                catch (Exception exception) when (batchResults.Count > 0)
                {
                    interruption = $"The refresh stopped after some roots were reconciled. {exception.Message}";
                }

                var publication = batchResults.Count > 0
                    ? await snapshotPublisher.PublishAsync(CancellationToken.None)
                    : AudioLocationPublicationResult.Success;
                return new AudioLocationRefreshOutcome(
                    batchResults.Count,
                    batchResults.Sum(result => result.DiscLocations.Count),
                    batchResults.Sum(result => result.AudioFileLocations.Count),
                    batchResults.Sum(result => result.Issues.Count),
                    batchResults,
                    publication.WarningMessage,
                    interruption);
            },
            cancellationToken);

        return results;
    }

    private void HandleStartupScanStateChanged(object? sender, EventArgs e)
    {
        RaiseStartupScanStateChanged();
    }

    public async Task<AudioLocationForgetOperationResult> ForgetAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default)
    {
        if (maintenanceService is null)
        {
            throw new InvalidOperationException("Audio-location maintenance is unavailable.");
        }

        return await maintenanceService.ForgetAsync(targets, cancellationToken);
    }

    private void HandleSnapshotPublished(object? sender, AudioLocationSnapshotPublishedEventArgs args)
    {
        void Deliver()
        {
            var version = args.State.Version;
            long delivered;
            do
            {
                delivered = Interlocked.Read(ref deliveredVersion);
                if (version != ChangeVersion || version <= delivered)
                {
                    return;
                }
            }
            while (Interlocked.CompareExchange(ref deliveredVersion, version, delivered) != delivered);

            var handlers = LocationsChanged;
            if (handlers is null || version != ChangeVersion)
            {
                return;
            }

            foreach (EventHandler handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(this, EventArgs.Empty);
                }
                catch (Exception)
                {
                    // A failed view observer cannot suppress delivery to other views.
                }
            }
        }

        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(Deliver));
            return;
        }

        if (synchronizationContext is not null
            && SynchronizationContext.Current != synchronizationContext)
        {
            synchronizationContext.Post(
                _ => Deliver(),
                null);
            return;
        }

        Deliver();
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
