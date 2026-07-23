using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Services;

public sealed class AudioLocationStartupScanService : IAudioLocationStartupScanService
{
    private readonly IAudioLocationSnapshot snapshot;
    private readonly IAudioLocationScanService scanService;
    private readonly IAudioLocationScanBatchGate batchGate;
    private readonly object stateLock = new();
    private AudioLocationStartupScanState current = AudioLocationStartupScanState.NotStarted;
    private Task completion = Task.CompletedTask;
    private bool hasStarted;

    public AudioLocationStartupScanService(
        IAudioLocationSnapshot snapshot,
        IAudioLocationScanService scanService,
        IAudioLocationScanBatchGate batchGate)
    {
        this.snapshot = snapshot;
        this.scanService = scanService;
        this.batchGate = batchGate;
    }

    public AudioLocationStartupScanState Current
    {
        get
        {
            lock (stateLock)
            {
                return current;
            }
        }
    }

    public Task Completion
    {
        get
        {
            lock (stateLock)
            {
                return completion;
            }
        }
    }

    public event EventHandler? StateChanged;

    public void Start(CancellationToken cancellationToken = default)
    {
        lock (stateLock)
        {
            if (hasStarted)
            {
                return;
            }

            hasStarted = true;
            current = AudioLocationStartupScanState.Running(0);
            completion = Task.Run(() => RunContainedAsync(cancellationToken), CancellationToken.None);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task RunContainedAsync(CancellationToken cancellationToken)
    {
        try
        {
            await snapshot.RefreshAsync(cancellationToken);
            var roots = snapshot.Current.Roots.ToArray();
            Publish(AudioLocationStartupScanState.Running(roots.Length) with
            {
                CurrentRootKey = roots.FirstOrDefault()?.Key
            });

            var results = new List<AudioLocationScanResult>();
            var failures = new List<AudioLocationStartupScanFailure>();
            await batchGate.RunAsync(
                async token =>
                {
                    for (var index = 0; index < roots.Length; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        var root = roots[index];
                        try
                        {
                            results.Add(await scanService.ScanAsync(
                                new AudioLocationScanRequest(
                                    root.Key,
                                    AudioLocationScanScope.Root,
                                    []),
                                token,
                                snapshotRefreshMode: AudioLocationSnapshotRefreshMode.Deferred));
                        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception exception)
                        {
                            failures.Add(new AudioLocationStartupScanFailure(
                                root.Key,
                                exception.Message));
                        }

                        Publish(new AudioLocationStartupScanState(
                            AudioLocationStartupScanPhase.Running,
                            index + 1,
                            roots.Length,
                            index + 1 < roots.Length ? roots[index + 1].Key : null,
                            results.ToArray(),
                            failures.ToArray(),
                            null));
                    }

                    return true;
                },
                cancellationToken);

            await snapshot.RefreshAsync(cancellationToken);
            var hasIssues = failures.Count > 0
                || results.Any(result => !result.RootEnumerationSucceeded || result.Issues.Count > 0);
            Publish(new AudioLocationStartupScanState(
                hasIssues
                    ? AudioLocationStartupScanPhase.CompletedWithIssues
                    : AudioLocationStartupScanPhase.Completed,
                roots.Length,
                roots.Length,
                null,
                results.ToArray(),
                failures.ToArray(),
                null));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            var state = Current;
            Publish(state with
            {
                Phase = AudioLocationStartupScanPhase.Cancelled,
                CurrentRootKey = null
            });
        }
        catch (Exception exception)
        {
            var state = Current;
            Publish(state with
            {
                Phase = AudioLocationStartupScanPhase.Failed,
                CurrentRootKey = null,
                FailureMessage = exception.Message
            });
        }
    }

    private void Publish(AudioLocationStartupScanState state)
    {
        lock (stateLock)
        {
            current = state;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
