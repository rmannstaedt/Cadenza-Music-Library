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
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Verifies SQL isolation, cancellation, and whole-attempt retry for the filepath snapshot.
public sealed class AudioLocationSnapshotConsistencyTests
{
    [Fact]
    public async Task A_restored_root_reconciliation_waits_for_a_snapshot_before_accessing_its_tables()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SnapshotFixture.CreateAsync(token);
        var root = await fixture.RestoreStorageRootAsync(token);
        var request = new AudioLocationScanRequest(root.Key, AudioLocationScanScope.Root, []);
        var filesystem = new WindowsAudioFilesystemReader(new AudioFolderNameParser(), new AudioTrackFileNameParser());
        var result = await filesystem.ScanAsync(root, request, token);
        result.AudioFileLocations.Should().HaveCount(2);

        var readProbe = new SnapshotLockProbe(pauseBeforeFiles: true);
        var writeProbe = new SnapshotLockProbe(pauseBeforeFiles: false);
        var reading = fixture.CreateRepository(readProbe).LoadSnapshotAsync(token);
        Task? reconciling = null;
        try
        {
            await readProbe.FileReadReached.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
            (await readProbe.RootLockMode.Task.WaitAsync(TimeSpan.FromSeconds(15), token)).Should().Be("Shared");

            reconciling = fixture.CreateRepository(writeProbe).ReconcileScanAsync(request, result, root.RootPath, token);
            (await writeProbe.ExclusiveLockCompatible.Task.WaitAsync(TimeSpan.FromSeconds(15), token)).Should().Be(0);
            writeProbe.RootLockMode.Task.IsCompleted.Should().BeFalse();
        }
        finally
        {
            readProbe.ContinueFileRead.TrySetResult();
            await Task.WhenAll(reading, reconciling ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(20), token);
        }

        (await writeProbe.RootLockMode.Task.WaitAsync(TimeSpan.FromSeconds(15), token)).Should().Be("Exclusive");
        var before = await reading;
        before.Roots.Single(storage => storage.Key == root.Key).IsUnavailable.Should().BeTrue();
        before.AudioFileLocations.Should().ContainSingle().Which.RelativeFilePath.Should().Be("01 Work.flac");

        var after = await fixture.CreateRepository().LoadSnapshotAsync(token);
        after.Roots.Single(storage => storage.Key == root.Key).IsUnavailable.Should().BeFalse();
        after.AudioFileLocations.Select(file => file.RelativeFilePath).Should().BeEquivalentTo("01 Work.flac", "02 Recovered.flac");
        after.AudioFileLocations.Should().OnlyContain(file => ReferenceEquals(file.DiscLocation, after.DiscLocations.Single()));
    }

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

    // Observes SQL's lock state in each repository transaction and holds the reader between queries.
    private sealed class SnapshotLockProbe(bool pauseBeforeFiles) : DbCommandInterceptor
    {
        public TaskCompletionSource<string> RootLockMode { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<int> ExclusiveLockCompatible { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FileReadReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ContinueFileRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!pauseBeforeFiles && command.CommandText.Contains("sys.sp_getapplock", StringComparison.Ordinal))
            {
                var compatible = await QueryLockAsync<int>(command,
                    "SELECT APPLOCK_TEST(N'public', @resource, 'Exclusive', 'Transaction');", cancellationToken);
                ExclusiveLockCompatible.TrySetResult(compatible);
            }

            return result;
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [AudioStorageRoots]", StringComparison.Ordinal))
            {
                var mode = await QueryLockAsync<string>(command,
                    "SELECT APPLOCK_MODE(N'public', @resource, 'Transaction');", cancellationToken);
                RootLockMode.TrySetResult(mode);
            }

            if (pauseBeforeFiles && command.CommandText.Contains("FROM [AudioFileLocations]", StringComparison.Ordinal))
            {
                FileReadReached.TrySetResult();
                await ContinueFileRead.Task.WaitAsync(cancellationToken);
            }

            return result;
        }

        private static async Task<T> QueryLockAsync<T>(DbCommand operation, string sql, CancellationToken cancellationToken)
        {
            using var command = operation.Connection!.CreateCommand();
            command.Transaction = operation.Transaction;
            command.CommandText = sql;
            var resource = command.CreateParameter();
            resource.ParameterName = "@resource";
            resource.Value = "Cadenza.AudioLocationSnapshot";
            command.Parameters.Add(resource);
            return (T)(await command.ExecuteScalarAsync(cancellationToken))!;
        }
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
        private DirectoryInfo? restoredStorage;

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
                    RelativeFolderPathKey = AudioPathKey.Create("0123 Album"),
                    NamingFormat = AudioFolderNamingFormat.Leading,
                    Status = AudioLocationStatus.Known
                };
                location.AudioFiles.Add(new AudioFileLocationEntity
                {
                    PhysicalTrackIndex = 1,
                    RelativeFilePath = "01 Work.flac",
                    RelativeFilePathKey = AudioPathKey.Create("01 Work.flac"),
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

        public AudioFileLocationRepository CreateRepository(IInterceptor? interceptor = null, bool retry = false) =>
            new(new TestFactory(Options(interceptor, retry)));

        public async Task<AudioStorageRoot> RestoreStorageRootAsync(CancellationToken token)
        {
            restoredStorage = Directory.CreateTempSubdirectory("CadenzaSnapshotRestore-");
            var offlineBase = Path.Combine(restoredStorage.FullName, "offline");
            var restoredBase = Path.Combine(restoredStorage.FullName, "music");
            var album = Directory.CreateDirectory(Path.Combine(offlineBase, "CLASSICAL", "0123 Album"));
            await File.WriteAllBytesAsync(Path.Combine(album.FullName, "01 Work.flac"), [], token);
            await File.WriteAllBytesAsync(Path.Combine(album.FullName, "02 Recovered.flac"), [], token);

            await using var context = CreateContext();
            var root = await context.AudioStorageRoots.SingleAsync(storage => storage.Key == "ClassicalMusic", token);
            root.RootPath = Path.Combine(restoredBase, "CLASSICAL");
            root.LastFailedScanUtc = DateTime.UtcNow.AddMinutes(-1);
            await context.SaveChangesAsync(token);
            Directory.Move(offlineBase, restoredBase);
            return new AudioStorageRoot(root.Key, root.DisplayName, root.RootPath, root.Role, root.PreferencePriority);
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var context = CreateContext();
                await context.Database.EnsureDeletedAsync();
            }
            finally
            {
                restoredStorage?.Delete(recursive: true);
            }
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
