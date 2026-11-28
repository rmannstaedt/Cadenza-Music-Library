using System.ComponentModel;
using System.Diagnostics;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Exercises the real child scan process against granted test catalogs and checks cancellation and containment.
public sealed class StartupAudioScanWorkerProcessTests
{
    private static string ExecutablePath => Path.Combine(AppContext.BaseDirectory, "Cadenza.exe");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Real_worker_reconciles_only_the_granted_catalog_and_publishes_one_snapshot(bool sourceRootUnavailable)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ScanFixture.CreateAsync(token);
        if (!sourceRootUnavailable)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fixture.UnavailableRoot)!);
        }

        var before = GetFixtureProcessIds();
        var snapshot = new AudioLocationSnapshot(new AudioFileLocationRepository(fixture.Factory));
        var publications = 0;
        snapshot.Published += (_, _) => Interlocked.Increment(ref publications);
        var service = new OutOfProcessAudioLocationStartupScanService(snapshot, fixture.CreateLauncher());

        service.Start(token);
        await service.Completion.WaitAsync(TimeSpan.FromSeconds(25), token);

        service.Current.Phase.Should().Be(sourceRootUnavailable
            ? AudioLocationStartupScanPhase.CompletedWithIssues
            : AudioLocationStartupScanPhase.Completed, service.Current.FailureMessage);
        service.Current.CompletedRootCount.Should().Be(2);
        service.Current.Results.Should().HaveCount(2);
        service.Current.Results.Sum(root => root.AudioFileCount).Should().Be(1);
        if (sourceRootUnavailable)
        {
            var unavailable = service.Current.Results.Single(root => !root.RootEnumerationSucceeded);
            unavailable.Issues.Should().ContainSingle().Which.Should().Be(new AudioLocationScanIssue(
                "unavailable-root", fixture.UnavailableRoot, AudioLocationStatus.UnavailableRoot,
                "The configured audio storage root is unavailable."));
        }

        service.Current.UpdatedGenreDiscCount.Should().Be(sourceRootUnavailable ? 0 : 1);
        publications.Should().Be(1);
        snapshot.Current.Version.Should().Be(1);
        snapshot.Current.AudioFileLocations.Should().ContainSingle()
            .Which.RelativeFilePath.Should().Be("01 - Fixture.flac");
        snapshot.Current.CatalogTracks.Should().ContainSingle().Which.Genre.Should().Be(sourceRootUnavailable
            ? nameof(TrackGenre.Classical)
            : nameof(TrackGenre.Baroque));
        GetFixtureProcessIds().Except(before).Should().BeEmpty();
        await using var availableLease = fixture.OperationLock.TryAcquire();
        availableLease.Should().NotBeNull();
    }

    [Fact]
    public async Task Cancelling_a_real_worker_waiting_for_the_location_lease_confirms_termination()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ScanFixture.CreateAsync(token);
        var before = GetFixtureProcessIds();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var snapshot = new AudioLocationSnapshot(new AudioFileLocationRepository(fixture.Factory));
        var service = new OutOfProcessAudioLocationStartupScanService(snapshot, fixture.CreateLauncher());
        var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.StateChanged += (_, _) =>
        {
            if (service.Current.IsRunning && service.Current.TotalRootCount == 2)
            {
                reported.TrySetResult();
            }
        };

        await using (var parentLease = fixture.OperationLock.TryAcquire())
        {
            parentLease.Should().NotBeNull();
            service.Start(cancellation.Token);
            try
            {
                await reported.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
                service.Current.CompletedRootCount.Should().Be(0);
                GetFixtureProcessIds().Except(before).Should().ContainSingle();
            }
            finally
            {
                cancellation.Cancel();
                await service.Completion.WaitAsync(TimeSpan.FromSeconds(8), token);
            }
        }

        service.Current.Phase.Should().Be(AudioLocationStartupScanPhase.Cancelled);
        GetFixtureProcessIds().Except(before).Should().BeEmpty();
        await using var releasedLease = fixture.OperationLock.TryAcquire();
        releasedLease.Should().NotBeNull();
        await using var verify = fixture.Factory.CreateDbContext();
        (await verify.AudioFileLocations.CountAsync(token)).Should().Be(0);
    }

    [Fact]
    public async Task Standalone_worker_flag_exits_without_opening_the_desktop_profile()
    {
        var token = TestContext.Current.CancellationToken;
        var startInfo = new ProcessStartInfo(ExecutablePath) { UseShellExecute = false, CreateNoWindow = true };
        startInfo.Environment.Remove(StartupAudioScanWorkerProtocol.PipeEnvironmentVariable);
        startInfo.ArgumentList.Add(StartupAudioScanWorkerProtocol.Argument);
        using var process = Process.Start(startInfo)!;
        try
        {
            await process.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(10), token);
            process.ExitCode.Should().Be(1);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                using var cleanupDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await process.WaitForExitAsync(cleanupDeadline.Token);
            }
        }
    }

    private static int[] GetFixtureProcessIds()
    {
        var ids = new List<int>();
        foreach (var process in Process.GetProcessesByName("Cadenza"))
        {
            using (process)
            {
                try
                {
                    if (string.Equals(process.MainModule?.FileName, ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    {
                        ids.Add(process.Id);
                    }
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
                {
                    // The process exited or belongs to a user session that cannot be inspected.
                }
            }
        }

        return ids.ToArray();
    }

    // Owns the disposable catalog, paths, and operation lock shared by the parent and child scan tests.
    private sealed class ScanFixture : IAsyncDisposable
    {
        private readonly DirectoryInfo directory;
        private readonly string connectionString;
        private readonly string coordinationDirectory;
        private readonly WindowsCatalogWriterProfile profile;

        private ScanFixture(DirectoryInfo directory)
        {
            this.directory = directory;
            var database = $"Cadenza_WorkerTransport_{Guid.NewGuid():N}";
            connectionString = $@"Server=(localdb)\MSSQLLocalDB;Database={database};Trusted_Connection=True;Encrypt=False";
            Factory = new FixtureFactory(new DbContextOptionsBuilder<CadenzaDbContext>().UseSqlServer(connectionString).Options);
            coordinationDirectory = Path.Combine(directory.FullName, "coordination");
            profile = new WindowsCatalogWriterProfile(coordinationDirectory);
            OperationLock = new WindowsAudioLocationOperationLock(coordinationDirectory);
            UnavailableRoot = Path.Combine(directory.FullName, "missing-volume", "missing-genre");
        }

        public IDbContextFactory<CadenzaDbContext> Factory { get; }
        public WindowsAudioLocationOperationLock OperationLock { get; }
        public string UnavailableRoot { get; }

        public static async Task<ScanFixture> CreateAsync(CancellationToken token)
        {
            var fixture = new ScanFixture(Directory.CreateTempSubdirectory("CadenzaWorkerTransport-"));
            try
            {
                await fixture.SeedAsync(token);
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        // Creates the production worker launcher with the fixture catalog, profile, and coordination directory.
        public StartupAudioScanWorkerLauncher CreateLauncher() =>
            new(connectionString, coordinationDirectory, profile, ExecutablePath);

        private async Task SeedAsync(CancellationToken token)
        {
            var rootPath = Path.Combine(directory.FullName, "available");
            var folder = Directory.CreateDirectory(Path.Combine(rootPath, "Fixture #0100"));
            await File.WriteAllBytesAsync(Path.Combine(folder.FullName, "01 - Fixture.flac"), [], token);
            await using var context = Factory.CreateDbContext();
            await context.Database.EnsureCreatedAsync(token);
            await new SqlCatalogWriterAdmission(Factory, profile).ClaimOrVerifyAsync(token);
            var roots = await context.AudioStorageRoots.OrderBy(root => root.Id).ToArrayAsync(token);
            foreach (var root in roots)
            {
                root.IsEnabled = false;
            }

            var baroque = roots.Single(root => root.Key == "BaroqueMusic");
            baroque.RootPath = rootPath;
            baroque.IsEnabled = true;
            var classical = roots.Single(root => root.Key == "ClassicalMusic");
            classical.RootPath = UnavailableRoot;
            classical.IsEnabled = true;
            var disc = new Disc { DiscIndex = 100, Title = "Fixture" };
            disc.Tracks.Add(new Track
            {
                TrackIndex = 1, Genre = TrackGenre.Classical, Composer = "Fixture composer", Title = "Fixture"
            });
            context.Discs.Add(disc);
            await context.SaveChangesAsync(token);
        }

        public async ValueTask DisposeAsync()
        {
            await using var context = Factory.CreateDbContext();
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
            directory.Delete(recursive: true);
        }
    }

    // Creates independent EF contexts so the scan's durable changes can be verified outside the child.
    private sealed class FixtureFactory(DbContextOptions<CadenzaDbContext> options)
        : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options);
    }
}
