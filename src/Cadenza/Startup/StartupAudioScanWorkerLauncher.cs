using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Cadenza.Application.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza;

// Starts, contains, and monitors the worker while retaining the parent side of the progress channel.
internal sealed class StartupAudioScanWorkerLauncher(
    string connectionString,
    string coordinationDirectory,
    WindowsCatalogWriterProfile writerProfile,
    string? executablePath = null) : IStartupAudioScanWorkerLauncher
{
    private static readonly TimeSpan LaunchTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(5);

    // Supervises the child process, verifies the private pipe peer, and returns its terminal scan outcome.
    public async Task<AudioLocationStartupScanState> RunAsync(
        Action<AudioLocationStartupScanState> publishProgress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(publishProgress);
        cancellationToken.ThrowIfCancellationRequested();
        var profileId = await writerProfile.ReadExistingAsync(cancellationToken);
        var channel = StartupScanWorkerPipe.CreateName();
        await using var pipe = StartupScanWorkerPipe.Listen(channel);
        using var job = StartupScanWorkerJob.Create();
        using var process = CreateProcess(channel);
        if (!process.Start())
        {
            throw new InvalidOperationException("The isolated startup scan worker could not be started.");
        }

        var jobAttached = false;
        try
        {
            // The child cannot see the catalog until Windows will terminate it if this parent disappears.
            StartupScanWorkerJob.Attach(job, process);
            jobAttached = true;
            TrySetBackgroundPriority(process);
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                deadline.CancelAfter(LaunchTimeout);
                try
                {
                    var connect = pipe.WaitForConnectionAsync(deadline.Token);
                    var exit = process.WaitForExitAsync(deadline.Token);
                    var first = await Task.WhenAny(connect, exit);
                    deadline.Token.ThrowIfCancellationRequested();
                    if (first == exit && !connect.IsCompletedSuccessfully)
                    {
                        throw new InvalidOperationException("The startup worker exited before connecting to its private channel.");
                    }

                    await connect;
                    if (!StartupScanWorkerPipe.IsChild(pipe, process.Id))
                    {
                        throw new InvalidDataException("The startup worker could not be verified on its private channel.");
                    }

                    await StartupAudioScanWorkerProtocol.WriteFrameAsync(pipe, new StartupScanWorkerGrant(
                        StartupAudioScanWorkerProtocol.Version, Environment.ProcessId,
                        connectionString, coordinationDirectory, profileId), deadline.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException("The startup worker did not connect to its private channel in time.");
                }
            }

            var terminal = await StartupAudioScanWorkerProtocol.ReadProgressAsync(pipe, publishProgress, cancellationToken);
            await process.WaitForExitAsync(cancellationToken).WaitAsync(ExitTimeout, cancellationToken);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"The isolated startup scan worker exited with code {process.ExitCode}.");
            }

            return terminal;
        }
        finally
        {
            pipe.Dispose();
            job.Dispose();
            if (!jobAttached && !process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                    // The ungranted worker exited while the launcher was closing its channel.
                }
            }

            await process.WaitForExitAsync().WaitAsync(ExitTimeout);
        }
    }

    private Process CreateProcess(string channel)
    {
        var path = executablePath ?? Environment.ProcessPath
            ?? throw new InvalidOperationException("Cadenza's executable path is unavailable.");
        var startInfo = new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory
        };
        startInfo.ArgumentList.Add(StartupAudioScanWorkerProtocol.Argument);
        startInfo.Environment[StartupAudioScanWorkerProtocol.PipeEnvironmentVariable] = channel;
        return new Process { StartInfo = startInfo };
    }

    private static void TrySetBackgroundPriority(Process process)
    {
        try
        {
            process.PriorityClass = ProcessPriorityClass.Idle;
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or Win32Exception)
        {
            // Process supervision remains in place when a host restricts priority changes.
        }
    }
}
