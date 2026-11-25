using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;

namespace Cadenza;

// Lets the parent scan service run a worker and receive its compact progress and terminal result.
internal interface IStartupAudioScanWorkerLauncher
{
    // Runs the child scan with a progress callback and cancellation owned by the parent.
    Task<AudioLocationStartupScanState> RunAsync(
        Action<AudioLocationStartupScanState> publishProgress,
        CancellationToken cancellationToken);
}

// Keeps the interactive scan lifecycle and shared snapshot publication in the parent WPF process.
internal sealed class OutOfProcessAudioLocationStartupScanService
    : IAudioLocationStartupScanService
{
    private readonly object stateLock = new();
    private readonly IAudioLocationSnapshotPublisher snapshotPublisher;
    private readonly IStartupAudioScanWorkerLauncher workerLauncher;
    private AudioLocationStartupScanState current = AudioLocationStartupScanState.NotStarted;
    private Task completion = Task.CompletedTask;
    private bool hasStarted;

    // Pairs the worker launcher with the parent-side snapshot publisher used at completion.
    public OutOfProcessAudioLocationStartupScanService(
        IAudioLocationSnapshot snapshot,
        IStartupAudioScanWorkerLauncher workerLauncher,
        IAudioLocationSnapshotPublisher? snapshotPublisher = null)
    {
        this.snapshotPublisher = snapshotPublisher ?? new AudioLocationSnapshotPublisher(snapshot);
        this.workerLauncher = workerLauncher;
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

    // Starts at most one worker run for the session and publishes observable progress to the workspace.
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

    // Publishes the terminal result and refreshes persisted evidence after the worker has completed.
    private async Task RunContainedAsync(CancellationToken cancellationToken)
    {
        AudioLocationStartupScanState terminalState;
        try
        {
            terminalState = await workerLauncher.RunAsync(
                state =>
                {
                    if (state.IsRunning)
                    {
                        Publish(state);
                    }
                },
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            terminalState = Current with
            {
                Phase = AudioLocationStartupScanPhase.Cancelled,
                CurrentRootKey = null
            };
        }
        catch (Exception exception)
        {
            terminalState = Current with
            {
                Phase = AudioLocationStartupScanPhase.Failed,
                CurrentRootKey = null,
                FailureMessage = exception.Message
            };
        }

        // SQL reconciliation occurs in the worker. Publish committed observations in the
        // desktop once, including a partial batch confirmed by worker progress.
        string? warning = null;
        if (terminalState.TotalRootCount > 0
            || terminalState.Phase is AudioLocationStartupScanPhase.Completed
                or AudioLocationStartupScanPhase.CompletedWithIssues)
        {
            using var shutdownPublication = new CancellationTokenSource();
            var token = cancellationToken;
            if (cancellationToken.IsCancellationRequested)
            {
                shutdownPublication.CancelAfter(TimeSpan.FromSeconds(2));
                token = shutdownPublication.Token;
            }

            warning = (await snapshotPublisher.PublishAsync(token)).WarningMessage;
        }

        Publish(terminalState with { SnapshotWarning = warning });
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
