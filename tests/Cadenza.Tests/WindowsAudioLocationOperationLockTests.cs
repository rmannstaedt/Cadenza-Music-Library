using System.Diagnostics;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Checks that another process can exclude Cadenza and that terminating it releases the file handle.
public sealed class WindowsAudioLocationOperationLockTests
{
    [Fact]
    public async Task Another_process_owns_the_lock_until_exit_and_waiting_can_be_cancelled()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("CadenzaLocationLock-");
        var operationLock = new WindowsAudioLocationOperationLock(directory.FullName);
        var admission = new AudioLocationOperationAdmission(
            operationLock, new AudioFolderOperationRepository(new UnusedDbContextFactory()));
        try
        {
            using var child = StartLockHolder(directory.FullName);
            try
            {
                var ready = await child.StandardOutput.ReadLineAsync(cancellationToken).AsTask()
                    .WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
                ready.Should().Be("ready");
                operationLock.TryAcquire().Should().BeNull();

                var attempt = () => admission.AcquireAsync(cancellationToken).AsTask();
                await attempt.Should().ThrowAsync<InvalidOperationException>().WithMessage("*in progress*");

                using var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var pending = admission.AcquireAsync(waitCancellation.Token, waitForAvailability: true).AsTask();
                pending.IsCompleted.Should().BeFalse();
                waitCancellation.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            }
            finally
            {
                if (!child.HasExited)
                {
                    child.Kill();
                    await child.WaitForExitAsync(CancellationToken.None);
                }
            }

            using var releaseDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            releaseDeadline.CancelAfter(TimeSpan.FromSeconds(10));
            await using var lease = await admission.AcquireAsync(
                releaseDeadline.Token, waitForAvailability: true, allowIncompleteJournal: true);
            operationLock.TryAcquire().Should().BeNull();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Process StartLockHolder(string directory)
    {
        var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var startInfo = new ProcessStartInfo(Path.Combine(
            systemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };
        startInfo.Environment["CADENZA_TEST_LOCATION_LOCK"] = Path.Combine(directory, "audio-locations.lock");
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add("""
            $ErrorActionPreference = 'Stop'
            $lease = [IO.File]::Open($env:CADENZA_TEST_LOCATION_LOCK, 'OpenOrCreate', 'ReadWrite', 'None')
            try {
                [Console]::WriteLine('ready')
                [Console]::Out.Flush()
                [void][Console]::ReadLine()
            } finally {
                $lease.Dispose()
            }
            """);
        return Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the fixture process.");
    }

    // A busy or cancelled operation must never reach journal persistence.
    private sealed class UnusedDbContextFactory : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() =>
            throw new InvalidOperationException("The location lock was bypassed.");
    }
}
