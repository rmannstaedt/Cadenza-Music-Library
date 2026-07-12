using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using FluentAssertions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Tests;

public sealed class DiscRepositoryTransactionTests
{
    [Fact]
    public async Task Add_range_recognizes_an_already_committed_retry_with_fresh_contexts()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var commitFailure = new CommitFailureInterceptor();
        var factory = new TestDbContextFactory(connectionString, commitFailure);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            factory.ResetCreatedContextCount();
            commitFailure.FailNextCommittedTransaction();
            var repository = new DiscRepository(factory);
            var disc = CreateDisc();

            await repository.AddRangeAsync(new[] { disc }, TestContext.Current.CancellationToken);

            factory.CreatedContextCount.Should().BeGreaterThanOrEqualTo(3);
            disc.Id.Should().BePositive();
            disc.Tracks.Single().Id.Should().BePositive();

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var persistedDiscs = await verificationContext.Discs
                .Include(candidate => candidate.Tracks)
                .ToArrayAsync(TestContext.Current.CancellationToken);

            persistedDiscs.Should().ContainSingle();
            persistedDiscs.Single().Tracks.Should().ContainSingle();
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Disc_index_retry_never_returns_an_index_from_an_uncertain_commit()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var commitFailure = new CommitFailureInterceptor();
        var factory = new TestDbContextFactory(connectionString, commitFailure);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            factory.ResetCreatedContextCount();
            commitFailure.FailNextCommittedTransaction();
            var repository = new DiscRepository(factory);

            var allocatedAfterRetry = await repository.AllocateNextDiscIndexAsync(
                TestContext.Current.CancellationToken);
            var followingAllocation = await repository.AllocateNextDiscIndexAsync(
                TestContext.Current.CancellationToken);

            factory.CreatedContextCount.Should().BeGreaterThanOrEqualTo(5);
            allocatedAfterRetry.Should().Be(2);
            followingAllocation.Should().Be(3);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Next_disc_index_is_not_reused_after_highest_disc_is_deleted()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var disc = CreateDisc();
            disc.DiscIndex = 1777;
            await repository.AddRangeAsync(new[] { disc }, TestContext.Current.CancellationToken);

            var firstAllocatedIndex = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);
            await repository.DeleteTracksAndDiscsAsync(
                Array.Empty<int>(),
                new[] { disc.Id },
                TestContext.Current.CancellationToken);
            var secondAllocatedIndex = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            firstAllocatedIndex.Should().Be(1778);
            secondAllocatedIndex.Should().Be(1779);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Replace_all_resets_next_disc_index_to_imported_catalog()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var initialDisc = CreateDisc();
            initialDisc.DiscIndex = 1777;
            await repository.AddRangeAsync(new[] { initialDisc }, TestContext.Current.CancellationToken);
            _ = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            var replacementDisc = CreateDisc();
            replacementDisc.DiscIndex = 42;
            await repository.ReplaceAllAsync(new[] { replacementDisc }, TestContext.Current.CancellationToken);

            var nextIndex = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            nextIndex.Should().Be(43);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Add_range_does_not_lower_existing_next_disc_index()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var highDisc = CreateDisc();
            highDisc.DiscIndex = 500;
            await repository.AddRangeAsync(new[] { highDisc }, TestContext.Current.CancellationToken);
            _ = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            var lowDisc = CreateDisc();
            lowDisc.DiscIndex = 42;
            await repository.AddRangeAsync(new[] { lowDisc }, TestContext.Current.CancellationToken);

            var nextIndex = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            nextIndex.Should().Be(502);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Index_preview_rows_start_at_lowest_disc_index_not_title_order()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var firstDisc = CreateDisc();
            firstDisc.DiscIndex = 1;
            firstDisc.Title = "Z First Disc";
            firstDisc.Tracks.Single().Title = "Disc One Track";

            var alphabeticallyEarlyDisc = CreateDisc();
            alphabeticallyEarlyDisc.DiscIndex = 8;
            alphabeticallyEarlyDisc.Title = "(Bach Oboenkonzerte)";
            alphabeticallyEarlyDisc.Tracks.Single().Title = "Disc Eight Track";

            var repository = new DiscRepository(factory);
            await repository.AddRangeAsync(
                new[] { alphabeticallyEarlyDisc, firstDisc },
                TestContext.Current.CancellationToken);

            var rowSource = new EfCoreLibraryViewRowSource(factory);
            var rows = await rowSource.GetPreviewTrackRowsAsync(
                LibraryPreviewRowShape.IndexDiscTrackRows,
                LibraryViewMode.AllDiscs,
                "index",
                null,
                1,
                TestContext.Current.CancellationToken);

            rows.Should().ContainSingle()
                .Which.Should().Match<CatalogTrackRow>(row =>
                    row.DiscIndex == 1
                    && row.TrackTitle == "Disc One Track");
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Conductor_preview_rows_follow_conductor_view_order()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var firstDisc = CreateDisc();
            firstDisc.DiscIndex = 1;
            firstDisc.Title = "Disc One";
            firstDisc.Tracks.Single().Conductor = "Zed Conductor";
            firstDisc.Tracks.Single().Title = "Disc One Track";

            var laterDiscWithFirstConductor = CreateDisc();
            laterDiscWithFirstConductor.DiscIndex = 8;
            laterDiscWithFirstConductor.Title = "Disc Eight";
            laterDiscWithFirstConductor.Tracks.Single().Conductor = "Aardvark Conductor";
            laterDiscWithFirstConductor.Tracks.Single().Title = "Disc Eight Track";

            var repository = new DiscRepository(factory);
            await repository.AddRangeAsync(
                new[] { firstDisc, laterDiscWithFirstConductor },
                TestContext.Current.CancellationToken);

            var rowSource = new EfCoreLibraryViewRowSource(factory);
            var rows = await rowSource.GetPreviewTrackRowsAsync(
                LibraryPreviewRowShape.TrackRows,
                LibraryViewMode.ByConductor,
                "conductor",
                null,
                1,
                TestContext.Current.CancellationToken);

            rows.Should().ContainSingle()
                .Which.Should().Match<CatalogTrackRow>(row =>
                    row.DiscIndex == 8
                    && row.Conductor == "Aardvark Conductor"
                    && row.TrackTitle == "Disc Eight Track");
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Added_discs_and_tracks_receive_last_modified_timestamp()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var beforeSave = DateTime.UtcNow.AddSeconds(-1);
            var repository = new DiscRepository(factory);
            await repository.AddRangeAsync(new[] { CreateDisc() }, TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedDisc = await verificationContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(TestContext.Current.CancellationToken);

            savedDisc.LastModified.Should().BeOnOrAfter(beforeSave);
            savedDisc.Tracks.Single().LastModified.Should().BeOnOrAfter(beforeSave);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Add_range_assigns_missing_track_indexes_per_disc()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var firstDisc = CreateDisc();
            firstDisc.Tracks.Add(new Track
            {
                Genre = TrackGenre.Classical,
                Composer = "Composer",
                Title = "Second Track",
                NotesMarkdown = ""
            });
            var secondDisc = CreateDisc();
            secondDisc.DiscIndex = 101;
            secondDisc.Tracks.Add(new Track
            {
                TrackIndex = 7,
                Genre = TrackGenre.Classical,
                Composer = "Composer",
                Title = "Existing Indexed Track",
                NotesMarkdown = ""
            });
            secondDisc.Tracks.Add(new Track
            {
                Genre = TrackGenre.Classical,
                Composer = "Composer",
                Title = "Missing Indexed Track",
                NotesMarkdown = ""
            });

            await repository.AddRangeAsync(new[] { firstDisc, secondDisc }, TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedDiscs = await verificationContext.Discs
                .Include(disc => disc.Tracks)
                .OrderBy(disc => disc.DiscIndex)
                .ToArrayAsync(TestContext.Current.CancellationToken);

            savedDiscs[0].Tracks
                .OrderBy(track => track.Title)
                .Select(track => track.TrackIndex)
                .Should().Equal(1, 2);
            savedDiscs[1].Tracks
                .OrderBy(track => track.Title)
                .Select(track => track.TrackIndex)
                .Should().Equal(7, 8, 9);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Add_track_assigns_next_track_index_on_disc()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var disc = CreateDisc();
            disc.Tracks.Single().TrackIndex = 4;
            await repository.AddRangeAsync(new[] { disc }, TestContext.Current.CancellationToken);

            await repository.AddTrackAsync(
                disc.Id,
                new Track
                {
                    TrackIndex = 1,
                    Genre = TrackGenre.Classical,
                    Composer = "Composer",
                    Title = "New Track",
                    NotesMarkdown = ""
                },
                TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var trackIndexes = await verificationContext.Tracks
                .OrderBy(track => track.Title)
                .Select(track => track.TrackIndex)
                .ToArrayAsync(TestContext.Current.CancellationToken);

            trackIndexes.Should().Equal(4, 5);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Disc_update_and_track_add_roll_back_together_when_track_insert_fails()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var disc = CreateDisc();
            await repository.AddRangeAsync(new[] { disc }, TestContext.Current.CancellationToken);
            disc.Title = "Updated disc title";
            var invalidTrack = new Track
            {
                Genre = TrackGenre.Classical,
                Composer = "Composer",
                Title = new string('x', 257),
                NotesMarkdown = ""
            };

            var act = () => repository.UpdateDiscAndAddTrackAsync(
                disc,
                invalidTrack,
                TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<DbUpdateException>();

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedDisc = await verificationContext.Discs
                .Include(candidate => candidate.Tracks)
                .SingleAsync(TestContext.Current.CancellationToken);

            savedDisc.Title.Should().Be("Original Disc");
            savedDisc.Tracks.Should().ContainSingle();
            savedDisc.Tracks.Single().Title.Should().Be("Existing Track");
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Selection_batch_move_assigns_target_indexes_and_deletes_all_empty_source_discs()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var firstSourceDisc = CreateDisc();
            var secondSourceDisc = CreateDisc();
            secondSourceDisc.DiscIndex = 101;
            var targetDisc = CreateDisc();
            targetDisc.DiscIndex = 102;
            targetDisc.Tracks.Single().TrackIndex = 3;
            await repository.AddRangeAsync(
                new[] { firstSourceDisc, secondSourceDisc, targetDisc },
                TestContext.Current.CancellationToken);

            var firstTrackToMove = firstSourceDisc.Tracks.Single();
            var secondTrackToMove = secondSourceDisc.Tracks.Single();
            firstTrackToMove.DiscId = targetDisc.Id;
            secondTrackToMove.DiscId = targetDisc.Id;
            await repository.UpdateDiscsAndTracksAsync(
                Array.Empty<Disc>(),
                new[] { firstTrackToMove, secondTrackToMove },
                discToCreate: null,
                TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var persistedDiscs = await verificationContext.Discs
                .Include(disc => disc.Tracks)
                .ToArrayAsync(TestContext.Current.CancellationToken);

            persistedDiscs.Should().ContainSingle()
                .Which.Id.Should().Be(targetDisc.Id);
            persistedDiscs.Single().Tracks
                .OrderBy(track => track.TrackIndex)
                .Select(track => track.TrackIndex)
                .Should().Equal(3, 4, 5);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Selection_batch_move_keeps_source_disc_when_a_track_remains()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var sourceDisc = CreateDisc();
            sourceDisc.Tracks.Add(new Track
            {
                TrackIndex = 2,
                Genre = TrackGenre.Classical,
                Composer = "Composer",
                Title = "Remaining Track",
                NotesMarkdown = ""
            });
            var targetDisc = CreateDisc();
            targetDisc.DiscIndex = 101;
            await repository.AddRangeAsync(new[] { sourceDisc, targetDisc }, TestContext.Current.CancellationToken);

            var trackToMove = sourceDisc.Tracks.Single(track => track.Title == "Existing Track");
            trackToMove.DiscId = targetDisc.Id;
            await repository.UpdateDiscsAndTracksAsync(
                Array.Empty<Disc>(),
                new[] { trackToMove },
                discToCreate: null,
                TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var persistedSourceDisc = await verificationContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(disc => disc.Id == sourceDisc.Id, TestContext.Current.CancellationToken);

            persistedSourceDisc.Tracks.Should().ContainSingle()
                .Which.Title.Should().Be("Remaining Track");
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Updating_track_refreshes_track_last_modified_timestamp()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var disc = CreateDisc();
            await repository.AddRangeAsync(new[] { disc }, TestContext.Current.CancellationToken);
            var originalTrackTimestamp = disc.Tracks.Single().LastModified;

            await Task.Delay(20, TestContext.Current.CancellationToken);

            var updatedTrack = disc.Tracks.Single();
            updatedTrack.Title = "Updated Track";
            await repository.UpdateTrackAsync(disc.Id, updatedTrack, TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedTrack = await verificationContext.Tracks
                .SingleAsync(TestContext.Current.CancellationToken);

            savedTrack.LastModified.Should().BeAfter(originalTrackTimestamp);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Selection_batch_update_rolls_back_created_disc_when_track_update_fails()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
                dbContext.Discs.Add(CreateDisc());
                await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);

            Func<Task> act = async () => await repository.UpdateDiscsAndTracksAsync(
                    Array.Empty<Disc>(),
                    new[] { CreateMissingTrackForNewDisc() },
                    new Disc
                    {
                        DiscIndex = 200,
                        Title = "New Disc",
                        Label = "New Label",
                        Quality = DiscQuality.Good,
                        NotesMarkdown = ""
                    },
                    TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("One or more selected tracks no longer exist.");

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedDiscs = await verificationContext.Discs
                .OrderBy(disc => disc.DiscIndex)
                .ToArrayAsync(TestContext.Current.CancellationToken);

            savedDiscs.Should().ContainSingle();
            savedDiscs.Single().DiscIndex.Should().Be(100);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    private static Disc CreateDisc()
    {
        return new Disc
        {
            DiscIndex = 100,
            Title = "Original Disc",
            Label = "Original Label",
            Quality = DiscQuality.Good,
            NotesMarkdown = "",
            Tracks =
            {
                new Track
                {
                    Genre = TrackGenre.Classical,
                    Composer = "Composer",
                    Title = "Existing Track",
                    NotesMarkdown = ""
                }
            }
        };
    }

    private static Track CreateMissingTrackForNewDisc()
    {
        return new Track
        {
            Id = 999_999,
            DiscId = 0,
            Genre = TrackGenre.Classical,
            Composer = "Composer",
            Title = "Missing Track",
            NotesMarkdown = ""
        };
    }

    private sealed class TestDbContextFactory : IDbContextFactory<MusicLibraryDbContext>
    {
        private readonly string connectionString;
        private readonly CommitFailureInterceptor? commitFailureInterceptor;
        private int createdContextCount;

        public TestDbContextFactory(
            string connectionString,
            CommitFailureInterceptor? commitFailureInterceptor = null)
        {
            this.connectionString = connectionString;
            this.commitFailureInterceptor = commitFailureInterceptor;
        }

        public int CreatedContextCount => Volatile.Read(ref createdContextCount);

        public void ResetCreatedContextCount()
        {
            Volatile.Write(ref createdContextCount, 0);
        }

        public MusicLibraryDbContext CreateDbContext()
        {
            Interlocked.Increment(ref createdContextCount);
            var optionsBuilder = new DbContextOptionsBuilder<MusicLibraryDbContext>()
                .UseSqlServer(
                    connectionString,
                    sqlServerOptions => sqlServerOptions.ExecutionStrategy(
                        dependencies => new CommitFailureExecutionStrategy(dependencies)));

            if (commitFailureInterceptor is not null)
            {
                optionsBuilder.AddInterceptors(commitFailureInterceptor);
            }

            return new MusicLibraryDbContext(optionsBuilder.Options);
        }

        public ValueTask<MusicLibraryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(CreateDbContext());
        }
    }

    private sealed class CommitFailureExecutionStrategy : ExecutionStrategy
    {
        public CommitFailureExecutionStrategy(ExecutionStrategyDependencies dependencies)
            : base(dependencies, maxRetryCount: 2, maxRetryDelay: TimeSpan.Zero)
        {
        }

        protected override bool ShouldRetryOn(Exception exception)
        {
            return exception is RetryableCommitException;
        }
    }

    private sealed class CommitFailureInterceptor : DbTransactionInterceptor
    {
        private int failNextCommit;

        public void FailNextCommittedTransaction()
        {
            Volatile.Write(ref failNextCommit, 1);
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref failNextCommit, 0) == 1)
            {
                throw new RetryableCommitException();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class RetryableCommitException : Exception
    {
    }
}
