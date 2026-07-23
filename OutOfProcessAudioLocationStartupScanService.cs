using System.Diagnostics;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary;

internal interface IStartupAudioScanWorkerLauncher
{
    Task<AudioLocationStartupScanState> RunAsync(
        Action<AudioLocationStartupScanState> publishProgress,
        CancellationToken cancellationToken);
}

internal sealed class OutOfProcessAudioLocationStartupScanService
    : IAudioLocationStartupScanService
{
    private readonly object stateLock = new();
    private readonly IAudioLocationSnapshot snapshot;
    private readonly IStartupAudioScanWorkerLauncher workerLauncher;
    private AudioLocationStartupScanState current = AudioLocationStartupScanState.NotStarted;
    private Task completion = Task.CompletedTask;
    private bool hasStarted;

    public OutOfProcessAudioLocationStartupScanService(
        IAudioLocationSnapshot snapshot,
        IStartupAudioScanWorkerLauncher? workerLauncher = null)
    {
        this.snapshot = snapshot;
        this.workerLauncher = workerLauncher ?? new StartupAudioScanWorkerLauncher();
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
            completion = RunContainedAsync(cancellationToken);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task RunContainedAsync(CancellationToken cancellationToken)
    {
        try
        {
            var terminalState = await workerLauncher.RunAsync(
                state =>
                {
                    if (state.IsRunning)
                    {
                        Publish(state);
                    }
                },
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // The worker owns filesystem enumeration and SQL reconciliation. Only the
            // final immutable display snapshot is materialized in the WPF process.
            await snapshot.RefreshAsync(cancellationToken);
            Publish(terminalState);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Publish(Current with
            {
                Phase = AudioLocationStartupScanPhase.Cancelled,
                CurrentRootKey = null
            });
        }
        catch (Exception exception)
        {
            Publish(Current with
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

internal sealed class StartupAudioScanWorkerLauncher : IStartupAudioScanWorkerLauncher
{
    public async Task<AudioLocationStartupScanState> RunAsync(
        Action<AudioLocationStartupScanState> publishProgress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(publishProgress);

        var executablePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Music Library's executable path is unavailable.");
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = AppContext.BaseDirectory
            },
            EnableRaisingEvents = true
        };
        process.StartInfo.ArgumentList.Add(StartupAudioScanWorkerProtocol.Argument);

        if (!process.Start())
        {
            throw new InvalidOperationException("The isolated startup scan worker could not be started.");
        }

        TrySetBackgroundPriority(process);
        using var cancellationRegistration = cancellationToken.Register(
            static state => TryTerminate((Process)state!),
            process);
        var errorReadTask = process.StandardError.ReadToEndAsync(cancellationToken);

        AudioLocationStartupScanState? terminalState = null;
        while (await process.StandardOutput.ReadLineAsync(cancellationToken) is { } line)
        {
            if (!StartupAudioScanWorkerProtocol.TryDeserialize(line, out var state)
                || state is null)
            {
                continue;
            }

            if (state.IsRunning)
            {
                publishProgress(state);
            }
            else
            {
                terminalState = state;
            }
        }

        await process.WaitForExitAsync(cancellationToken);
        var error = await errorReadTask;
        if (terminalState is not null)
        {
            return terminalState;
        }

        throw new InvalidOperationException(
            string.IsNullOrWhiteSpace(error)
                ? $"The isolated startup scan worker exited with code {process.ExitCode} without reporting completion."
                : $"The isolated startup scan worker failed: {error.Trim()}");
    }

    private static void TrySetBackgroundPriority(Process process)
    {
        try
        {
            process.PriorityClass = ProcessPriorityClass.Idle;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
                or NotSupportedException
                or System.ComponentModel.Win32Exception)
        {
            // Process isolation is the hard boundary. Priority lowering is an additional
            // responsiveness safeguard and may be unavailable under a restrictive host.
        }
    }

    private static void TryTerminate(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
                or NotSupportedException
                or System.ComponentModel.Win32Exception)
        {
        }
    }
}
