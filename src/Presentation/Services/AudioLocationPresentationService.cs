using System.IO;
using System.Windows.Threading;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;

namespace Cadenza.Presentation.Services;

// Pairs a retained disc path with the evidence status the editor displays.
public sealed record AudioDiscLocationDisplayItem(
    string Path,
    AudioLocationStatus Status);

// Carries the editor's path summary and detailed retained locations for the selected disc or discs.
public sealed record AudioDiscLocationDisplay(
    string DiscFilePaths,
    string Status,
    IReadOnlyCollection<AudioDiscLocationDisplayItem> Locations)
{
    public static AudioDiscLocationDisplay Unknown(string status = "unknown") =>
        new("unknown", status, []);
}

// Reports a manual scan's committed results, interruptions, and subsequent snapshot publication outcome.
public sealed record AudioLocationRefreshOutcome(
    int RootsScanned,
    int DiscLocationsFound,
    int AudioFilesFound,
    int IssueCount,
    IReadOnlyCollection<AudioLocationScanResult> Results,
    string? PublicationWarning = null,
    string? Interruption = null,
    int UpdatedGenreDiscCount = 0,
    int RepairGenreDiscCount = 0);

// Describes which catalog projections should refresh after verified genre changes or repairs.
internal sealed class CatalogGenreProjectionChangedEventArgs(
    IReadOnlySet<TrackGenre>? affectedGenres, bool savedGenresChanged) : EventArgs
{
    public bool SavedGenresChanged { get; } = savedGenresChanged;

    // Checks whether a view's genre is affected, treating a changed saved genre as relevant to complete-catalog reads.
    public bool Includes(string? genreFilter) => affectedGenres is null || (string.IsNullOrWhiteSpace(genreFilter)
        ? SavedGenresChanged
        : EnumDisplay.TryParseTrackGenre(genreFilter, out var genre) && affectedGenres.Contains(genre));
}

// Coordinates filepath snapshot state, startup and manual refresh, and location diagnostics for view models.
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
    private readonly AudioDiscGenreSynchronizer? genreSynchronizer;
    private readonly bool storageBindingsVerified;
    private readonly AudioLocationSnapshotState? snapshotBeforeStorageApply;
    private readonly AudioLocationSnapshotState? initialEffectiveSnapshot;
    private readonly SynchronizationContext? synchronizationContext;
    private readonly Dispatcher? dispatcher;
    private int startupScanNotificationPending;
    private long deliveredVersion;
    private AudioLocationSnapshotState? lastDeliveredSnapshot;
    private int startupComparedSnapshots;
    private int deliveredInitialStartupInvalidation;

    // Subscribes to snapshot and worker progress on the creating UI context and uses the effective storage bindings.
    public AudioLocationPresentationService(
        IAudioLocationSnapshot snapshot,
        IAudioLocationScanService scanService,
        IAudioLocationMaintenanceService? maintenanceService = null,
        IAudioLocationScanBatchGate? batchGate = null,
        IAudioLocationStartupScanService? startupScanService = null,
        IAudioFolderTransformationExecutionService? transformationService = null,
        IAudioLocationSnapshotPublisher? snapshotPublisher = null,
        AudioIntakeSnapshot? intakeSnapshot = null,
        AudioDiscGenreSynchronizer? genreSynchronizer = null,
        AudioStorageApplyResult? storage = null)
    {
        this.snapshot = snapshot;
        this.scanService = scanService;
        this.maintenanceService = maintenanceService;
        this.batchGate = batchGate ?? new AudioLocationScanBatchGate();
        this.startupScanService = startupScanService;
        this.transformationService = transformationService;
        this.snapshotPublisher = snapshotPublisher ?? new AudioLocationSnapshotPublisher(snapshot);
        this.intakeSnapshot = intakeSnapshot;
        this.genreSynchronizer = genreSynchronizer;
        storageBindingsVerified = storage is null || storage.CommittedBindings is not null;
        var startupSnapshot = snapshot.Current;
        if (storage is not null && storageBindingsVerified
            && !AudioStorageRootBinding.HaveSameBindings(storage.EffectiveRoots, startupSnapshot.Roots))
        {
            // Journal recovery may have published a snapshot before the startup rebinding transaction.
            snapshotBeforeStorageApply = startupSnapshot;
            initialEffectiveSnapshot = AudioLocationSnapshotState.Empty with { Roots = storage.EffectiveRoots };
        }
        if (Current.LoadedAtUtc != DateTime.MinValue)
        {
            lastDeliveredSnapshot = Current;
        }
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

    public AudioLocationSnapshotState Current
    {
        get
        {
            if (!storageBindingsVerified)
            {
                return AudioLocationSnapshotState.Empty;
            }

            var state = snapshot.Current;
            return ReferenceEquals(state, snapshotBeforeStorageApply) ? initialEffectiveSnapshot! : state;
        }
    }
    public AudioIntakeState Intake => intakeSnapshot?.Current ?? AudioIntakeState.NotScanned;
    public IReadOnlyCollection<AudioFolderRecoveryIssue> PendingFolderRecovery { get; private set; } = [];
    public long ChangeVersion => Current.Version;
    public AudioLocationStartupScanState StartupScanState =>
        startupScanService?.Current ?? AudioLocationStartupScanState.NotStarted;

    public event EventHandler? LocationsChanged;
    public event EventHandler? CatalogGenresChanged;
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

    // Refreshes the shared intake inventory when the current workspace has a staging reader.
    public Task RefreshIntakeAsync(CancellationToken cancellationToken) =>
        intakeSnapshot?.RefreshAsync(cancellationToken) ?? Task.CompletedTask;

    // Loads the committed snapshot after recording any unresolved journal issues under the verified bindings.
    public async Task LoadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        if (!storageBindingsVerified)
        {
            return;
        }

        await RefreshRecoveryIssuesAsync(cancellationToken);
        await snapshot.RefreshAsync(cancellationToken);
    }

    // Updates the pending rename evidence displayed while recovery is unresolved.
    public async Task RefreshRecoveryIssuesAsync(CancellationToken cancellationToken = default)
    {
        if (transformationService is not null)
        {
            PendingFolderRecovery = await transformationService.ReadRecoveryIssuesAsync(cancellationToken);
        }
    }

    // Retries journal recovery and returns any publication warning for the workspace to surface.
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

    // Builds the read-only editor path display from retained observations for the selected saved discs.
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

        var state = Current;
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

    // Runs the requested scan batch, verifies affected genres, and republishes the shared snapshot once.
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
        var requestedRootKeys = rootKeys?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = await batchGate.RunAsync(
            async token =>
            {
                var beforeRefresh = Current;
                var batchResults = new List<AudioLocationScanResult>();
                string? interruption = null;
                var genreOutcome = AudioDiscGenreApplyResult.NoChanges;
                try
                {
                    foreach (var root in beforeRefresh.Roots.Where(
                                 root => requestedRootKeys is null || requestedRootKeys.Contains(root.Key)))
                    {
                        token.ThrowIfCancellationRequested();
                        batchResults.Add(await scanService.ScanAsync(
                            new AudioLocationScanRequest(root.Key, scope, selectedDiscs),
                            token, progress, AudioLocationSnapshotRefreshMode.Deferred));
                    }

                    genreOutcome = await VerifyDiscGenresAsync(
                        beforeRefresh, scope == AudioLocationScanScope.Selected ? selectedDiscs : null,
                        batchResults, progress, token);
                    interruption = genreOutcome.WarningMessage;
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
                    interruption,
                    genreOutcome.UpdatedDiscCount,
                    genreOutcome.RepairDiscCount);
            },
            cancellationToken);

        return results;
    }

    // Completes the root evidence needed to verify a scoped scan's possible disc moves.
    private async Task<AudioDiscGenreApplyResult> VerifyDiscGenresAsync(
        AudioLocationSnapshotState beforeRefresh,
        IReadOnlyCollection<AudioCatalogDiscIdentity>? selection,
        List<AudioLocationScanResult> results,
        IProgress<AudioLocationScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (genreSynchronizer is null)
        {
            return AudioDiscGenreApplyResult.NoChanges;
        }

        if (results.Count < beforeRefresh.Roots.Count)
        {
            selection = AudioDiscGenreSynchronizer.FindDiscsToVerify(beforeRefresh, results, selection);
            if (selection.Count == 0)
            {
                return AudioDiscGenreApplyResult.NoChanges;
            }

            // Reuse the pane's observations. Checking only these discs keeps other roots' inventory scoped.
            var checkedRootKeys = results.Select(result => result.RootKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var root in beforeRefresh.Roots.Where(root => !checkedRootKeys.Contains(root.Key)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                results.Add(await scanService.ScanAsync(
                    new AudioLocationScanRequest(root.Key, AudioLocationScanScope.Selected, selection),
                    cancellationToken, progress, AudioLocationSnapshotRefreshMode.Deferred));
            }
        }

        return await genreSynchronizer.SynchronizeAsync(results, selection, cancellationToken);
    }

    private void HandleStartupScanStateChanged(object? sender, EventArgs e)
    {
        RaiseStartupScanStateChanged();
    }

    // Runs explicit observation maintenance and exposes the result to all workspace consumers.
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

            if (version != ChangeVersion)
            {
                return;
            }

            var previous = Interlocked.Exchange(ref lastDeliveredSnapshot, args.State);
            if (previous is not null && StartupScanState.Phase != AudioLocationStartupScanPhase.NotStarted)
            {
                Interlocked.Exchange(ref startupComparedSnapshots, 1);
            }
            NotifyLocationObservers(LocationsChanged);
            if (previous is not null && GetGenreChanges(previous, args.State) is { } change)
            {
                NotifyLocationObservers(CatalogGenresChanged, change);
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
                        DeliverStartupScanStateChanged();
                    }));
            }

            return;
        }

        if (synchronizationContext is not null
            && SynchronizationContext.Current != synchronizationContext)
        {
            synchronizationContext.Post(
                _ => DeliverStartupScanStateChanged(),
                null);
            return;
        }

        DeliverStartupScanStateChanged();
    }

    private void DeliverStartupScanStateChanged()
    {
        var startup = StartupScanState;
        if (!startup.IsRunning && startup.TotalRootCount > 0 && Current.Version > 0
            && Volatile.Read(ref startupComparedSnapshots) == 0
            && Interlocked.Exchange(ref deliveredInitialStartupInvalidation, 1) == 0)
        {
            NotifyLocationObservers(CatalogGenresChanged, new CatalogGenreProjectionChangedEventArgs(null, true));
        }

        StartupScanStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static CatalogGenreProjectionChangedEventArgs? GetGenreChanges(
        AudioLocationSnapshotState before, AudioLocationSnapshotState after)
    {
        var previous = before.CatalogTracks.ToDictionary(track => track.TrackId, track => track.Genre);
        var affected = new HashSet<TrackGenre>();
        var savedGenresChanged = false;
        foreach (var track in after.CatalogTracks)
        {
            if (!previous.TryGetValue(track.TrackId, out var oldGenre)
                || string.Equals(oldGenre, track.Genre, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            savedGenresChanged = true;
            if (EnumDisplay.TryParseTrackGenre(oldGenre, out var parsedOld))
            {
                affected.Add(parsedOld);
            }
            if (EnumDisplay.TryParseTrackGenre(track.Genre, out var parsedNew))
            {
                affected.Add(parsedNew);
            }
        }

        var changedPlacements = ActivePlacements(before).ToHashSet();
        changedPlacements.SymmetricExceptWith(ActivePlacements(after));
        affected.UnionWith(changedPlacements.Select(move => move.DestinationGenre));
        return affected.Count > 0 || savedGenresChanged
            ? new CatalogGenreProjectionChangedEventArgs(affected, savedGenresChanged) : null;
    }

    private static IEnumerable<(int DiscId, TrackGenre DestinationGenre)> ActivePlacements(AudioLocationSnapshotState state) =>
        state.GenreMoves.Where(move => move.DestinationStillBound).Select(move => (move.DiscId, move.DestinationGenre));

    private void NotifyLocationObservers(EventHandler? handlers, EventArgs? args = null)
    {
        foreach (EventHandler handler in handlers?.GetInvocationList() ?? [])
        {
            try
            {
                handler(this, args ?? EventArgs.Empty);
            }
            catch (Exception)
            {
                // A view observer cannot suppress delivery to other views.
            }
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
