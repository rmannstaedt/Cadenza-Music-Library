using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using FluentAssertions;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Exercises SQL editor and import transactions, including retry after uncertain commits and allocation after deletion.
public sealed class DiscRepositoryTransactionTests
{
    [Fact]
    public async Task Add_range_recognizes_an_already_committed_retry_with_fresh_contexts()
    {
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
            var discPortableId = disc.PortableId;
            var trackPortableId = disc.Tracks.Single().PortableId;

            await repository.AddRangeAsync(new[] { disc }, TestContext.Current.CancellationToken);

            factory.CreatedContextCount.Should().BeGreaterThanOrEqualTo(3);
            disc.Id.Should().BePositive();
            disc.Tracks.Single().Id.Should().BePositive();

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var persistedDiscs = await verificationContext.Discs
                .Include(candidate => candidate.Tracks)
                .ToArrayAsync(TestContext.Current.CancellationToken);

            persistedDiscs.Should().ContainSingle();
            persistedDiscs.Single().PortableId.Should().Be(discPortableId);
            persistedDiscs.Single().Tracks.Should().ContainSingle().Which.PortableId.Should().Be(trackPortableId);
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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
    public async Task Index_stream_starts_at_lowest_disc_index_not_title_order()
    {
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
            var rows = new List<CatalogTrackRow>();
            await foreach (var row in rowSource.StreamIndexTrackRowsAsync(TestContext.Current.CancellationToken))
            {
                rows.Add(row);
            }

            rows.Select(row => (row.DiscIndex, row.TrackTitle)).Should()
                .Equal((1, "Disc One Track"), (8, "Disc Eight Track"));
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Conductor_results_supply_each_conductor_category()
    {
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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

            var query = new CadenzaQueryService(repository, new EfCoreLibraryViewRowSource(factory));
            var rows = await query.SearchRowsAsync(null, LibraryViewMode.ByConductor, "conductor", null,
                TestContext.Current.CancellationToken);

            rows.Select(row => (row.DiscIndex, row.Category, row.Conductor)).Should()
                .BeEquivalentTo(new[]
                {
                    (8, "Aardvark Conductor", (string?)"Aardvark Conductor"),
                    (1, "Zed Conductor", (string?)"Zed Conductor")
                });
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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
            await repository.AddRangeAsync(new[] { CreateDisc() }, TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedDisc = await verificationContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(TestContext.Current.CancellationToken);

            savedDisc.LastModified.Should().NotBe(default);
            savedDisc.Tracks.Single().LastModified.Should().NotBe(default);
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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
    public async Task New_disc_recovers_committed_identity_without_allocating_another_number()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var commitFailure = new CommitFailureInterceptor();
        var factory = new TestDbContextFactory(connectionString, commitFailure);
        await using var setup = await factory.CreateDbContextAsync(cancellationToken);
        try
        {
            await setup.Database.EnsureCreatedAsync(cancellationToken);
            var repository = new DiscRepository(factory);
            var draft = CreateDisc();
            draft.DiscIndex = 0;
            factory.ResetCreatedContextCount();
            commitFailure.FailNextCommittedTransaction();

            var saved = await repository.AddDiscAsync(draft, cancellationToken);

            factory.CreatedContextCount.Should().BeGreaterThanOrEqualTo(3);
            saved.DiscIndex.Should().Be(1);
            saved.Id.Should().BePositive();
            saved.Tracks.Should().ContainSingle().Which.Id.Should().BePositive();
            await using var verification = await factory.CreateDbContextAsync(cancellationToken);
            (await verification.Discs.CountAsync(cancellationToken)).Should().Be(1);
            (await verification.Tracks.CountAsync(cancellationToken)).Should().Be(1);
            (await verification.CatalogStates.SingleAsync(cancellationToken)).NextDiscIndex.Should().Be(2);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task New_track_verifies_acknowledgement_loss_and_recovers_when_verification_is_unavailable(
        bool verificationUnavailable)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var commitFailure = new CommitFailureInterceptor();
        var factory = new TestDbContextFactory(connectionString, commitFailure);
        await using var setup = await factory.CreateDbContextAsync(cancellationToken);
        try
        {
            await setup.Database.EnsureCreatedAsync(cancellationToken);
            var repository = new DiscRepository(factory);
            var disc = CreateDisc();
            await repository.AddRangeAsync([disc], cancellationToken);
            disc.Title = "Edited with new track";
            var track = new Track { Genre = TrackGenre.Classical, Composer = "Composer", Title = "New track" };
            commitFailure.OnNextCommittedTransaction(() =>
            {
                factory.ContextCreationBlocked = verificationUnavailable;
                throw new CommitAcknowledgementException();
            });
            factory.ResetCreatedContextCount();

            if (verificationUnavailable)
            {
                var save = () => repository.UpdateDiscAndAddTrackAsync(disc, track, cancellationToken);
                await save.Should().ThrowAsync<CadenzaEditorInsertUnconfirmedException>();
                track.Id.Should().Be(0);
                factory.ContextCreationBlocked = false;
            }
            else
            {
                await repository.UpdateDiscAndAddTrackAsync(disc, track, cancellationToken);
                factory.CreatedContextCount.Should().BeGreaterThanOrEqualTo(4);
            }

            await using var verification = await factory.CreateDbContextAsync(cancellationToken);
            var savedDisc = await verification.Discs.Include(d => d.Tracks).SingleAsync(cancellationToken);
            savedDisc.Title.Should().Be(disc.Title);
            savedDisc.Tracks.Should().HaveCount(2);
            var persistedTrack = savedDisc.Tracks.Single(candidate => candidate.PortableId == track.PortableId);
            var retried = await repository.UpdateDiscAndAddTrackAsync(disc, track, cancellationToken);
            retried.Id.Should().Be(persistedTrack.Id);
            retried.DiscId.Should().Be(savedDisc.Id);
            retried.TrackIndex.Should().Be(2);
            (await verification.Tracks.CountAsync(cancellationToken)).Should().Be(2);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task Disc_update_and_track_add_roll_back_together_when_track_insert_fails()
    {
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
                TestContext.Current.CancellationToken,
                allowLocationChanges: true);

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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
                TestContext.Current.CancellationToken,
                allowLocationChanges: true);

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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
                TestContext.Current.CancellationToken,
                allowLocationChanges: true);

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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
        var databaseName = $"CadenzaTests_{Guid.NewGuid():N}";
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
                    TestContext.Current.CancellationToken,
                    allowLocationChanges: true);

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

    // Provides fresh contexts and records whether retry makes a separate persistence attempt.
    private sealed class TestDbContextFactory : IDbContextFactory<CadenzaDbContext>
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

        public bool ContextCreationBlocked { get; set; }

        public void ResetCreatedContextCount()
        {
            Volatile.Write(ref createdContextCount, 0);
        }

        public CadenzaDbContext CreateDbContext()
        {
            if (ContextCreationBlocked)
            {
                throw new InvalidOperationException("Test verification connection unavailable.");
            }

            Interlocked.Increment(ref createdContextCount);
            var optionsBuilder = new DbContextOptionsBuilder<CadenzaDbContext>()
                .UseSqlServer(
                    connectionString,
                    sqlServerOptions => sqlServerOptions.ExecutionStrategy(
                        dependencies => new CommitFailureExecutionStrategy(dependencies)));

            if (commitFailureInterceptor is not null)
            {
                optionsBuilder.AddInterceptors(commitFailureInterceptor);
            }

            return new CadenzaDbContext(optionsBuilder.Options);
        }

        public ValueTask<CadenzaDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(CreateDbContext());
        }
    }

    // Recognizes only the fixture's retryable fault so tests can control the provider's retry outcome.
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

    // Injects a selected acknowledgement failure after commit to verify whether the next attempt can recognize it.
    private sealed class CommitFailureInterceptor : DbTransactionInterceptor
    {
        private Action? onNextCommittedTransaction;

        public void FailNextCommittedTransaction()
        {
            OnNextCommittedTransaction(() => throw new RetryableCommitException());
        }

        public void OnNextCommittedTransaction(Action onCommitted)
        {
            Interlocked.Exchange(ref onNextCommittedTransaction, onCommitted);
        }

        // Runs the pending fault or callback at the real commit boundary for the selected test attempt.
        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Exchange(ref onNextCommittedTransaction, null)?.Invoke();
            return Task.CompletedTask;
        }
    }

    // Distinguishes a lost commit acknowledgement from other database failures in transaction tests.
    private sealed class CommitAcknowledgementException : Exception
    {
    }

    // Signals the transaction failure the fixture's execution strategy is expected to retry.
    private sealed class RetryableCommitException : Exception
    {
    }
}
