using System.Diagnostics;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Filesystem;

public sealed class WindowsExternalProcessLauncher : IExternalProcessLauncher
{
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

            using var process = Process.Start(startInfo);
            return Task.FromResult(process is null
                ? new ExternalProcessLaunchResult(false, "Windows did not start the requested process.")
                : new ExternalProcessLaunchResult(true));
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
