using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Verifies SQL isolation, cancellation, and whole-attempt retry for the filepath snapshot.
public sealed class AudioLocationSnapshotConsistencyTests
{
    [Fact]
    public async Task A_writer_cannot_change_folder_observations_between_the_folder_and_file_reads()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await SnapshotFixture.CreateAsync(cancellationToken);
        var pause = new SnapshotReadPause { Enabled = true };
        var repository = fixture.CreateRepository(pause);
        var reading = repository.LoadSnapshotAsync(cancellationToken);
        try
        {
            await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            pause.Isolation.Should().Be(IsolationLevel.Serializable);

            await using var writer = fixture.CreateContext();
            var delete = () => writer.Database.ExecuteSqlAsync(
                $"SET LOCK_TIMEOUT 350; DELETE FROM [DiscFolderLocations] WHERE [Id] = {fixture.FolderId};",
                cancellationToken);
            var exception = await delete.Should().ThrowAsync<SqlException>();
            exception.Which.Number.Should().Be(1222);
        }
        finally
        {
            pause.Continue.TrySetResult();
        }

        var before = await reading;
        before.DiscLocations.Should().ContainSingle();
        before.AudioFileLocations.Should().ContainSingle().Which.DiscLocation
            .Should().BeSameAs(before.DiscLocations.Single());

        await using (var writer = fixture.CreateContext())
        {
            await writer.Database.ExecuteSqlAsync(
                $"DELETE FROM [DiscFolderLocations] WHERE [Id] = {fixture.FolderId};", cancellationToken);
        }

        var after = await repository.LoadSnapshotAsync(cancellationToken);
        after.CatalogTracks.Should().BeEquivalentTo(before.CatalogTracks);
        after.DiscLocations.Should().BeEmpty();
        after.AudioFileLocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_cancelled_read_keeps_the_last_successful_snapshot_and_releases_the_read_lock()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await SnapshotFixture.CreateAsync(cancellationToken);
        var pause = new SnapshotReadPause();
        var snapshot = new AudioLocationSnapshot(fixture.CreateRepository(pause));
        await snapshot.RefreshAsync(cancellationToken);
        var before = snapshot.Current;
        pause.Enabled = true;
        using var refreshCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var refreshing = snapshot.RefreshAsync(refreshCancellation.Token);
        try
        {
            await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
        finally
        {
            refreshCancellation.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refreshing);
        snapshot.Current.Should().BeSameAs(before);
        await using var writer = fixture.CreateContext();
        await writer.Database.ExecuteSqlAsync(
            $"SET LOCK_TIMEOUT 350; DELETE FROM [DiscFolderLocations] WHERE [Id] = {fixture.FolderId};",
            cancellationToken);
        await snapshot.RefreshAsync(cancellationToken);
        snapshot.Current.DiscLocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_transient_file_read_failure_retries_all_snapshot_queries_in_a_new_context()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await SnapshotFixture.CreateAsync(cancellationToken);
        var failure = new FailFirstFileRead();
        var loaded = await fixture.CreateRepository(failure, retry: true).LoadSnapshotAsync(cancellationToken);

        failure.RootReadContextIds.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        failure.IsolationLevels.Should().Equal(IsolationLevel.Serializable, IsolationLevel.Serializable);
        loaded.DiscLocations.Should().ContainSingle();
        loaded.AudioFileLocations.Should().ContainSingle().Which.DiscLocation
            .Should().BeSameAs(loaded.DiscLocations.Single());
    }

    // Pauses the first folder query after SQL executes it and before the file query starts.
    private sealed class SnapshotReadPause : DbCommandInterceptor
    {
        private int hit;
        public bool Enabled { get; set; }
        public IsolationLevel? Isolation { get; private set; }
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.Contains("FROM [DiscFolderLocations]", StringComparison.Ordinal)
                && Interlocked.Exchange(ref hit, 1) == 0)
            {
                Isolation = command.Transaction?.IsolationLevel;
                Reached.TrySetResult();
                try
                {
                    await Continue.Task.WaitAsync(cancellationToken);
                }
                catch
                {
                    await result.DisposeAsync();
                    throw;
                }
            }

            return result;
        }
    }

    // Simulates a transient failure after the root, track, and folder queries have succeeded.
    private sealed class FailFirstFileRead : DbCommandInterceptor
    {
        private bool failed;
        public List<Guid> RootReadContextIds { get; } = [];
        public List<IsolationLevel?> IsolationLevels { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [AudioStorageRoots]", StringComparison.Ordinal))
            {
                RootReadContextIds.Add(eventData.Context!.ContextId.InstanceId);
                IsolationLevels.Add(command.Transaction?.IsolationLevel);
            }

            if (!failed && command.CommandText.Contains("FROM [AudioFileLocations]", StringComparison.Ordinal))
            {
                failed = true;
                throw new TimeoutException("Simulated transient SQL read failure.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    // Gives the observer and independent writer separate contexts on a disposable catalog.
    private sealed class SnapshotFixture : IAsyncDisposable
    {
        private readonly string connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database=CadenzaSnapshotTests_{Guid.NewGuid():N};Trusted_Connection=True;Encrypt=False";

        public long FolderId { get; private set; }

        public static async Task<SnapshotFixture> CreateAsync(CancellationToken cancellationToken)
        {
            var fixture = new SnapshotFixture();
            try
            {
                await using var context = fixture.CreateContext();
                await context.Database.EnsureCreatedAsync(cancellationToken);
                var root = await context.AudioStorageRoots.SingleAsync(
                    storage => storage.Key == "ClassicalMusic", cancellationToken);
                var disc = new Disc { DiscIndex = 123, Title = "Snapshot fixture" };
                disc.Tracks.Add(new Track { TrackIndex = 1, Genre = TrackGenre.Classical, Composer = "Composer", Title = "Work" });
                var location = new DiscFolderLocationEntity
                {
                    AudioStorageRoot = root,
                    Disc = disc,
                    ObservedDiscIndex = disc.DiscIndex,
                    RelativeFolderPath = "0123 Album",
                    RelativeFolderPathKey = "snapshot-folder",
                    NamingFormat = AudioFolderNamingFormat.Leading,
                    Status = AudioLocationStatus.Known
                };
                location.AudioFiles.Add(new AudioFileLocationEntity
                {
                    PhysicalTrackIndex = 1,
                    RelativeFilePath = "01 Work.flac",
                    RelativeFilePathKey = "snapshot-file",
                    Status = AudioLocationStatus.Known
                });
                context.DiscFolderLocations.Add(location);
                await context.SaveChangesAsync(cancellationToken);
                fixture.FolderId = location.Id;
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        public CadenzaDbContext CreateContext() => new(Options());

        public AudioFileLocationRepository CreateRepository(IInterceptor interceptor, bool retry = false) =>
            new(new TestFactory(Options(interceptor, retry)));

        public async ValueTask DisposeAsync()
        {
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }

        private DbContextOptions<CadenzaDbContext> Options(IInterceptor? interceptor = null, bool retry = false)
        {
            var options = new DbContextOptionsBuilder<CadenzaDbContext>().UseSqlServer(connectionString, provider =>
            {
                if (retry)
                {
                    provider.EnableRetryOnFailure(maxRetryCount: 1, maxRetryDelay: TimeSpan.FromMilliseconds(10),
                        errorNumbersToAdd: null);
                }
            });
            if (interceptor is not null)
            {
                options.AddInterceptors(interceptor);
            }

            return options.Options;
        }
    }

    // Reproduces the fresh-context retry boundary used by the application.
    private sealed class TestFactory(DbContextOptions<CadenzaDbContext> options) : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options);
    }
}
