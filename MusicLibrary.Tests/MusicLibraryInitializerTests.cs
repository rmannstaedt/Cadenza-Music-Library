using FluentAssertions;
using Microsoft.Extensions.Options;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Options;
using MusicLibrary.Application.Services;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Tests;

public sealed class MusicLibraryInitializerTests
{
    [Fact]
    public async Task Empty_catalog_prompts_for_csv_and_imports_selected_file()
    {
        var repository = new FakeDiscRepository();
        var importService = new FakeMusicImportService();
        var selectedPath = Path.Combine("C:", "Import", "music.csv");
        var pathProvider = new FakeStartupCsvImportPathProvider(selectedPath);
        var initializer = CreateInitializer(repository, importService, pathProvider);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        pathProvider.RequestedConfiguredPaths.Should().ContainSingle().Which.Should().Be("datasources\\music-export.csv");
        importService.ImportedPaths.Should().ContainSingle().Which.Should().Be(selectedPath);
        repository.AddedDiscs.Should().ContainSingle();
    }

    [Fact]
    public async Task Empty_catalog_cancel_starts_without_importing()
    {
        var repository = new FakeDiscRepository();
        var importService = new FakeMusicImportService();
        var pathProvider = new FakeStartupCsvImportPathProvider(null);
        var initializer = CreateInitializer(repository, importService, pathProvider);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        pathProvider.RequestedConfiguredPaths.Should().ContainSingle();
        importService.ImportedPaths.Should().BeEmpty();
        repository.AddedDiscs.Should().BeEmpty();
    }

    [Fact]
    public async Task Existing_catalog_does_not_prompt_for_csv()
    {
        var repository = new FakeDiscRepository { HasAnyResult = true };
        var importService = new FakeMusicImportService();
        var pathProvider = new FakeStartupCsvImportPathProvider(Path.Combine("C:", "Import", "music.csv"));
        var initializer = CreateInitializer(repository, importService, pathProvider);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        pathProvider.RequestedConfiguredPaths.Should().BeEmpty();
        importService.ImportedPaths.Should().BeEmpty();
        repository.AddedDiscs.Should().BeEmpty();
    }

    [Fact]
    public async Task Replacement_import_uses_configured_path_without_prompting()
    {
        var repository = new FakeDiscRepository { HasAnyResult = true };
        var importService = new FakeMusicImportService();
        var pathProvider = new FakeStartupCsvImportPathProvider(Path.Combine("C:", "Import", "music.csv"));
        var options = new MusicLibraryImportOptions
        {
            ReplaceDatabaseFromCsvOnStartup = true,
            SourceCsvPath = "datasources\\music-export.csv"
        };
        var initializer = CreateInitializer(repository, importService, pathProvider, options);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        pathProvider.RequestedConfiguredPaths.Should().BeEmpty();
        importService.ImportedPaths.Should().ContainSingle()
            .Which.Should().EndWith(Path.Combine("datasources", "music-export.csv"));
        repository.ReplacedDiscs.Should().ContainSingle();
        repository.AddedDiscs.Should().BeEmpty();
    }

    private static MusicLibraryInitializer CreateInitializer(
        FakeDiscRepository repository,
        FakeMusicImportService importService,
        FakeStartupCsvImportPathProvider pathProvider,
        MusicLibraryImportOptions? options = null)
    {
        return new MusicLibraryInitializer(
            new FakeMusicDatabaseMigrator(),
            repository,
            importService,
            pathProvider,
            Options.Create(options ?? new MusicLibraryImportOptions()));
    }

    private static Disc CreateDisc()
    {
        var disc = new Disc
        {
            Id = 1,
            DiscIndex = 1,
            Title = "Imported Disc"
        };
        disc.Tracks.Add(new Track
        {
            Id = 1,
            DiscId = 1,
            Genre = TrackGenre.Baroque,
            Title = "Imported Track",
            Composer = "Imported Composer"
        });
        return disc;
    }

    private sealed class FakeMusicDatabaseMigrator : IMusicDatabaseMigrator
    {
        public Task MigrateAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakeStartupCsvImportPathProvider(string? path) : IStartupCsvImportPathProvider
    {
        public List<string> RequestedConfiguredPaths { get; } = new();

        public Task<string?> SelectCsvPathAsync(
            string configuredPath,
            CancellationToken cancellationToken = default)
        {
            RequestedConfiguredPaths.Add(configuredPath);
            return Task.FromResult(path);
        }
    }

    private sealed class FakeMusicImportService : IMusicImportService
    {
        public List<string> ImportedPaths { get; } = new();

        public Task<IReadOnlyCollection<Disc>> ImportAsync(
            string csvPath,
            CancellationToken cancellationToken = default)
        {
            ImportedPaths.Add(csvPath);
            return Task.FromResult<IReadOnlyCollection<Disc>>(new[] { CreateDisc() });
        }
    }

    private sealed class FakeDiscRepository : IDiscRepository
    {
        public bool HasAnyResult { get; init; }

        public List<Disc> AddedDiscs { get; } = new();

        public List<Disc> ReplacedDiscs { get; } = new();

        public Task<bool> HasAnyAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(HasAnyResult);
        }

        public Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
        {
            AddedDiscs.AddRange(discs);
            return Task.CompletedTask;
        }

        public Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
        {
            ReplacedDiscs.AddRange(discs);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Disc>>(Array.Empty<Disc>());
        }

        public Task<IReadOnlyCollection<Disc>> GetPreviewDiscsWithTracksAsync(
            string? genreFilter,
            int discCount,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Disc>>(Array.Empty<Disc>());
        }

        public Task<Disc?> GetDiscWithTracksByIdAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Disc?>(null);
        }

        public Task<bool> DiscIndexExistsAsync(
            int discIndex,
            int? excludingDiscId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<int> AllocateNextDiscIndexAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(1);
        }

        public Task DeleteTracksAndDiscsAsync(
            IReadOnlyCollection<int> trackIds,
            IReadOnlyCollection<int> discIds,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<Disc> AddDiscAsync(Disc disc, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(disc);
        }

        public Task<Track> AddTrackAsync(
            int discId,
            Track track,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(track);
        }

        public Task<Track> UpdateTrackAsync(
            int discId,
            Track track,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(track);
        }

        public Task UpdateDiscAsync(
            Disc disc,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(
            IReadOnlyCollection<Disc> discsToUpdate,
            IReadOnlyCollection<Track> tracks,
            Disc? discToCreate,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<SavedTrackIdentity>>(Array.Empty<SavedTrackIdentity>());
        }
    }
}
