using System.Diagnostics;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Filesystem;

public sealed class WindowsExternalProcessLauncher : IExternalProcessLauncher
{
    private readonly Func<ProcessStartInfo, Process?> startProcess;

    public WindowsExternalProcessLauncher()
        : this(Process.Start)
    {
    }

    internal WindowsExternalProcessLauncher(Func<ProcessStartInfo, Process?> startProcess)
    {
        this.startProcess = startProcess;
    }

    public Task<ExternalProcessLaunchResult> LaunchAsync(
        ExternalProcessRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = request.TargetPath,
                UseShellExecute = request.LaunchMode == ExternalProcessLaunchMode.ShellOpen
            };

            if (startInfo.UseShellExecute && request.Arguments.Count > 0)
            {
                return Task.FromResult(new ExternalProcessLaunchResult(
                    false,
                    "Shell-open requests cannot contain process arguments."));
            }

            foreach (var argument in request.Arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = startProcess(startInfo);

            // Shell execution may successfully hand the file to an existing application
            // without returning a new process wrapper. Absence of an exception is the
            // only handoff result Windows provides in that case.
            return Task.FromResult(startInfo.UseShellExecute || process is not null
                ? new ExternalProcessLaunchResult(true)
                : new ExternalProcessLaunchResult(false, "Windows did not start the requested process."));
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or System.ComponentModel.Win32Exception
            or IOException
            or UnauthorizedAccessException)
        {
            return Task.FromResult(new ExternalProcessLaunchResult(false, exception.Message));
        }
    }
}
