using System.IO;
using System.IO.Pipes;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza;

// Runs the isolated startup scan using the catalog access and lifetime supplied by its admitted parent.
internal static class StartupAudioScanWorkerHost
{
    private static readonly TimeSpan GrantTimeout = TimeSpan.FromSeconds(10);

    // Validates the parent grant and process supervision before invoking any catalog or scan work.
    public static async Task<int> RunAsync()
    {
        var channel = Environment.GetEnvironmentVariable(StartupAudioScanWorkerProtocol.PipeEnvironmentVariable);
        if (!StartupScanWorkerPipe.IsChannelName(channel))
        {
            return 1;
        }

        try
        {
            await using var pipe = StartupScanWorkerPipe.ConnectTo(channel!);
            using var grantDeadline = new CancellationTokenSource(GrantTimeout);
            await pipe.ConnectAsync(grantDeadline.Token);
            var grant = await StartupAudioScanWorkerProtocol.ReadFrameAsync<StartupScanWorkerGrant>(pipe, grantDeadline.Token);
            if (grant is not { Version: StartupAudioScanWorkerProtocol.Version }
                || !StartupScanWorkerPipe.IsParent(pipe, grant.ParentProcessId)
                || !StartupScanWorkerJob.IsCurrentProcessSupervised()
                || string.IsNullOrWhiteSpace(grant.ConnectionString)
                || string.IsNullOrWhiteSpace(grant.CoordinationDirectory)
                || !Path.IsPathFullyQualified(grant.CoordinationDirectory)
                || grant.WriterProfileId == Guid.Empty)
            {
                return 1;
            }

            using var cancellation = new CancellationTokenSource();
            var parentConnection = WatchParentAsync(pipe, cancellation);
            try
            {
                var terminal = await RunGrantedScanAsync(pipe, grant, cancellation.Token);
                await StartupAudioScanWorkerProtocol.WriteFrameAsync(
                    pipe, StartupAudioScanWorkerProtocol.Terminal(terminal), cancellation.Token);
                return 0;
            }
            finally
            {
                await cancellation.CancelAsync();
                await parentConnection;
            }
        }
        catch (Exception)
        {
            // This path has no authenticated progress channel or the parent has closed it.
            // Keep the bootstrap payload and connection details out of process output.
            return 1;
        }
    }

    // Verifies the existing writer identity and runs the scan batch with its worker-only dependencies.
    private static async Task<AudioLocationStartupScanState> RunGrantedScanAsync(
        PipeStream pipe,
        StartupScanWorkerGrant grant,
        CancellationToken cancellationToken)
    {
        var empty = AudioLocationStartupScanState.Running(0);
        try
        {
            var profile = new WindowsCatalogWriterProfile(grant.CoordinationDirectory);
            if (await profile.ReadExistingAsync(cancellationToken) != grant.WriterProfileId)
            {
                throw new CatalogWriterAdmissionException("The local catalog writer profile changed before the startup scan.");
            }

            var factory = new WorkerDbContextFactory(grant.ConnectionString);
            await new SqlCatalogWriterAdmission(factory, profile).VerifyExistingAsync(cancellationToken);
            var repository = new AudioFileLocationRepository(factory);
            var admission = new AudioLocationOperationAdmission(
                new WindowsAudioLocationOperationLock(grant.CoordinationDirectory), new AudioFolderOperationRepository(factory));
            var scanner = new AudioLocationRootScanner(
                new WindowsAudioFilesystemReader(new AudioFolderNameParser(), new AudioTrackFileNameParser()),
                repository, admission, repository);
            var genres = new AudioDiscGenreSynchronizer(new AudioDiscGenreRepository(factory), admission);
            var scan = new AudioLocationStartupScanService(repository, scanner, new AudioLocationScanBatchGate(), genres);
            var reconciledCount = 0;
            return await scan.RunAsync(async (state, token) =>
            {
                if (state.CompletedRootCount == 0)
                {
                    await StartupAudioScanWorkerProtocol.WriteFrameAsync(
                        pipe, StartupAudioScanWorkerProtocol.Started(state), token);
                    return;
                }

                await StartupAudioScanWorkerProtocol.WriteCompletedRootAsync(
                    pipe, state, state.Results.Count > reconciledCount, token);
                reconciledCount = state.Results.Count;
            }, cancellationToken);
        }
        catch (CatalogWriterAdmissionException exception)
        {
            return empty with { Phase = AudioLocationStartupScanPhase.Failed, FailureMessage = exception.Message };
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return empty with
            {
                Phase = AudioLocationStartupScanPhase.Failed,
                FailureMessage = "The startup scan could not open the selected catalog."
            };
        }
    }

    // Cancels the scan when the parent pipe closes so child work cannot outlive the interactive session.
    private static async Task WatchParentAsync(PipeStream pipe, CancellationTokenSource cancellation)
    {
        try
        {
            // After granting the catalog, the parent only reads. A closed channel or an
            // unexpected command cancels the worker.
            await pipe.ReadAtLeastAsync(new byte[1], 1, throwOnEndOfStream: false, cancellation.Token);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
        }
        finally
        {
            cancellation.Cancel();
        }
    }

    // Builds worker SQL contexts from the connection in the authenticated parent grant.
    private sealed class WorkerDbContextFactory(string connectionString) : IDbContextFactory<CadenzaDbContext>
    {
        private readonly DbContextOptions<CadenzaDbContext> options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(connectionString, options => options
                .UseCompatibilityLevel(CadenzaDbContext.SqlServerCompatibilityLevel)
                .EnableRetryOnFailure())
            .Options;

        // Creates a worker context using the same Music index comparison culture as the desktop host.
        public CadenzaDbContext CreateDbContext() => new(options, CadenzaHostFactory.MusicIndexOrderCulture);
    }
}
