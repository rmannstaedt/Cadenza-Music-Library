using System.Data.Common;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Verifies that preview, approval evidence, transaction writes, and commit confirmation agree for native incremental imports.
public sealed class IncrementalImportApprovalTests
{
    private static readonly DateTime Baseline = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private const string RootKey = "NeoclassicalMusic";
    private const string FolderPath = "Album #0042";

    [Fact]
    public async Task Preview_and_cancel_leave_catalog_inventory_and_receipts_unchanged()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var operations = new CadenzaBackupOperations(fixture.Service, TestAudioLocationOperationAdmission.Instance);

        var approval = await operations.PrepareIncrementalImportAsync(fixture.BackupPath, token);
        approval.Summary.Should().Be(new CadenzaBackupImportResult(0, 1, 1, 1, 0, 0));
        approval.Changes.Select(change => (change.Action, change.DiscIndex, change.TrackIndex))
            .Should().Equal(
                (CadenzaIncrementalImportChangeKind.Update, 42, (int?)null),
                (CadenzaIncrementalImportChangeKind.Update, 42, (int?)1),
                (CadenzaIncrementalImportChangeKind.Add, 42, (int?)2),
                (CadenzaIncrementalImportChangeKind.Inventory, 42, (int?)null));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await FluentActions.Awaiting(() => operations.ApplyIncrementalImportAsync(approval, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();

        await fixture.VerifyInitialStateAsync(token);
    }

    [Fact]
    public async Task Notes_and_same_count_inventory_changes_show_the_exact_values_before_apply()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var original = JsonSerializer.Deserialize<CadenzaBackupDocument>(
            await File.ReadAllTextAsync(fixture.BackupPath, token))!;
        var disc = original.Discs.Single();
        var oldNotes = "Previous note with\nits second line.";
        var newNotes = $"Proposed note with\n{new string('a', 540)}\nits final line.";
        await using (var catalog = fixture.Factory.CreateDbContext())
        {
            await catalog.Tracks.ExecuteUpdateAsync(update => update.SetProperty(track => track.NotesMarkdown, oldNotes), token);
        }
        var changed = original with
        {
            Discs = [disc with
            {
                LastModifiedUtc = null,
                Tracks = [disc.Tracks.First() with { Title = "Old track", NotesMarkdown = newNotes }]
            }]
        };
        await File.WriteAllTextAsync(fixture.BackupPath, JsonSerializer.Serialize(changed), token);

        var approval = await fixture.PrepareAsync(token);
        var trackChange = approval.Changes.Single(change => change.Action == CadenzaIncrementalImportChangeKind.Update);
        trackChange.FieldChanges.Should().Contain(new CadenzaIncrementalFieldChange("Notes", oldNotes, newNotes));
        trackChange.FieldChanges.Should().NotContain(change => change.Field == "Title");
        var inventory = approval.Changes.Single(change => change.Action == CadenzaIncrementalImportChangeKind.Inventory);
        inventory.InventoryEffects.Should().Contain(effect => effect.Action == CadenzaIncrementalInventoryAction.Keep
            && effect.RelativeFolderPath == FolderPath && effect.RelativeFilePath == null);
        inventory.InventoryEffects.Should().Contain(effect => effect.Action == CadenzaIncrementalInventoryAction.Retire
            && effect.RelativeFilePath == "01 - Old.flac" && effect.ProposedStatus == nameof(AudioLocationStatus.Stale));
        inventory.InventoryEffects.Should().Contain(effect => effect.Action == CadenzaIncrementalInventoryAction.Add
            && effect.RelativeFilePath == "01 - New.flac" && effect.ProposedStatus == nameof(AudioLocationStatus.Unverified));

        var review = new IncrementalImportReviewViewModel(approval, allowLegacyReview: false);
        review.SelectedDetails.Should().Contain(oldNotes).And.Contain(newNotes);
        review.SelectedChange = review.Rows.Single(row => row.Change == inventory);
        review.SelectedDetails.Should().Contain(Path.Combine(changed.AudioStorageRoots!.Single().RootPath, FolderPath, "01 - Old.flac"))
            .And.Contain("01 - New.flac");
        (await fixture.Service.ApplyIncrementalImportAsync(approval, token)).Status.Should().Be(CadenzaIncrementalImportStatus.Committed);

        await using var verification = fixture.Factory.CreateDbContext();
        (await verification.Tracks.SingleAsync(token)).NotesMarkdown.Should().Be(newNotes);
        (await verification.AudioFileLocations.OrderBy(file => file.Id).Select(file => file.Status).ToArrayAsync(token))
            .Should().Equal(AudioLocationStatus.Stale, AudioLocationStatus.Unverified);
    }

    [Fact]
    public async Task Substituted_bytes_invalidate_even_an_equivalent_backup()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var approval = await fixture.PrepareAsync(token);
        await File.AppendAllTextAsync(fixture.BackupPath, "\n", token);

        var outcome = await fixture.Service.ApplyIncrementalImportAsync(approval, token);

        outcome.Status.Should().Be(CadenzaIncrementalImportStatus.StalePreview);
        outcome.Result.Should().BeNull();
        await fixture.VerifyInitialStateAsync(token);
    }

    [Fact]
    public async Task Preview_and_apply_handle_catalog_and_inventory_key_sets_above_the_sql_parameter_limit()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var original = JsonSerializer.Deserialize<CadenzaBackupDocument>(
            await File.ReadAllTextAsync(fixture.BackupPath, token))!;
        var template = original.Discs.Single();
        var folder = original.DiscFileLocations!.Single();
        var newFolders = Enumerable.Range(1, 2_105).Select(index => folder with
        {
            RelativeFolderPath = $@"Imported copy {index}\{folder.RelativeFolderPath}"
        }).ToArray();
        var file = original.AudioFileLocations!.Single();
        var large = original with
        {
            Discs =
            [
                template,
                .. Enumerable.Range(100, 2_105).Select(index =>
                    template with
                    {
                        DiscIndex = index,
                        LastModifiedUtc = null,
                        PortableId = Guid.NewGuid(),
                        Tracks = [template.Tracks.First() with { LastModifiedUtc = null, PortableId = Guid.NewGuid() }]
                    })
            ],
            DiscFileLocations = newFolders,
            AudioFileLocations = newFolders.Select(location =>
                file with { DiscRelativeFolderPath = location.RelativeFolderPath }).ToArray()
        };
        await File.WriteAllTextAsync(fixture.BackupPath, JsonSerializer.Serialize(large), token);

        var approval = await fixture.PrepareAsync(token);
        var outcome = await fixture.Service.ApplyIncrementalImportAsync(approval, token);

        outcome.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
        outcome.Result!.SkippedDiscCount.Should().Be(2_105);
        await using var dbContext = fixture.Factory.CreateDbContext();
        (await dbContext.AudioFileLocations.CountAsync(
            location => location.Status == AudioLocationStatus.Unverified, token)).Should().Be(2_105);
        (await dbContext.IncrementalImportReceipts.CountAsync(token)).Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_catalog_or_inventory_change_invalidates_an_approval_with_identical_counts(bool changeInventory)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var approval = await fixture.PrepareAsync(token);
        await using (var dbContext = fixture.Factory.CreateDbContext())
        {
            if (changeInventory)
            {
                await dbContext.AudioFileLocations.ExecuteUpdateAsync(
                    update => update.SetProperty(file => file.PhysicalTrackIndex, 8), token);
            }
            else
            {
                await dbContext.Tracks.ExecuteUpdateAsync(
                    update => update.SetProperty(track => track.Title, "Changed elsewhere"), token);
            }
        }

        var freshApproval = await fixture.PrepareAsync(token);
        freshApproval.Summary.Should().Be(approval.Summary);
        var outcome = await fixture.Service.ApplyIncrementalImportAsync(approval, token);

        outcome.Status.Should().Be(CadenzaIncrementalImportStatus.StalePreview);
        await fixture.VerifyInitialStateAsync(
            token, changeInventory ? "Old track" : "Changed elsewhere", changeInventory ? 8 : 1);
    }

    [Fact]
    public async Task Competing_previews_commit_only_one_approved_set_of_changes()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var first = await fixture.PrepareAsync(token);
        var second = await fixture.PrepareAsync(token);
        var service = new CadenzaBackupService(fixture.CreateFactory(retry: true));

        var outcomes = await Task.WhenAll(
            service.ApplyIncrementalImportAsync(first, token), service.ApplyIncrementalImportAsync(second, token));

        outcomes.Select(outcome => outcome.Status).Should().BeEquivalentTo(new[]
        {
            CadenzaIncrementalImportStatus.Committed, CadenzaIncrementalImportStatus.StalePreview
        });
        var committed = outcomes[0].Status == CadenzaIncrementalImportStatus.Committed ? first : second;
        await fixture.VerifyCommittedAsync(committed, token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_lost_acknowledgement_is_resolved_with_a_fresh_context_and_replays_the_receipt(bool retry)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var approval = await fixture.PrepareAsync(token);
        var interruption = new CommitInterruption(afterCommit: true, useNonRetryingError: true);
        var factory = fixture.CreateFactory(retry: retry, interceptor: interruption);
        var service = new CadenzaBackupService(factory);

        var applied = await service.ApplyIncrementalImportAsync(approval, token);
        applied.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
        applied.Result.Should().Be(approval.Summary);
        factory.CreatedContextCount.Should().Be(4, "verification must open a fresh context after the commit error");
        File.Delete(fixture.BackupPath);
        var replayed = await service.ApplyIncrementalImportAsync(approval, token);
        replayed.Should().Be(applied);
        interruption.FailureCount.Should().Be(1);
        await fixture.VerifyCommittedAsync(approval, token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_rolled_back_attempt_revalidates_the_original_preview_before_retrying(bool changeSource)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var approval = await fixture.PrepareAsync(token);
        var interruption = new CommitInterruption(
            afterCommit: false, changeSource ? () => File.AppendAllText(fixture.BackupPath, "\n") : null);
        var factory = fixture.CreateFactory(retry: true, interceptor: interruption);
        var service = new CadenzaBackupService(factory);

        var outcome = await service.ApplyIncrementalImportAsync(approval, token);

        interruption.FailureCount.Should().Be(1);
        factory.CreatedContextCount.Should().BeGreaterThanOrEqualTo(3);
        if (changeSource)
        {
            outcome.Status.Should().Be(CadenzaIncrementalImportStatus.StalePreview);
            await fixture.VerifyInitialStateAsync(token);
        }
        else
        {
            outcome.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
            outcome.Result.Should().Be(approval.Summary);
            await fixture.VerifyCommittedAsync(approval, token);
        }
    }

    [Fact]
    public async Task An_unavailable_receipt_check_is_reported_as_indeterminate_and_can_be_retried()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await ImportFixture.CreateAsync(token);
        var approval = await fixture.PrepareAsync(token);
        var blockConnection = false;
        var interruption = new CommitInterruption(afterCommit: true, () => blockConnection = true);
        var factory = fixture.CreateFactory(interceptor: interruption,
            beforeCreate: () =>
            {
                if (blockConnection)
                {
                    throw new InvalidOperationException("Simulated SQL disconnection.");
                }
            });
        var service = new CadenzaBackupService(factory);

        var outcome = await service.ApplyIncrementalImportAsync(approval, token);
        outcome.Status.Should().Be(CadenzaIncrementalImportStatus.Indeterminate);
        outcome.Result.Should().BeNull();
        outcome.Message.Should().Contain(approval.OperationId.ToString());
        await fixture.VerifyCommittedAsync(approval, token);

        blockConnection = false;
        var replay = await service.ApplyIncrementalImportAsync(approval, token);
        replay.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
        replay.Result.Should().Be(approval.Summary);
        await fixture.VerifyCommittedAsync(approval, token);
    }

    // Owns the disposable import file and SQL catalog used to test stale reviews and uncertain outcomes.
    private sealed class ImportFixture : IAsyncDisposable
    {
        private readonly string connectionString;

        private ImportFixture(string connectionString, string backupPath)
        {
            this.connectionString = connectionString;
            BackupPath = backupPath;
            Factory = CreateFactory();
            Service = new CadenzaBackupService(Factory);
        }

        public string BackupPath { get; }
        public ContextFactory Factory { get; }
        public CadenzaBackupService Service { get; }

        public static async Task<ImportFixture> CreateAsync(CancellationToken cancellationToken)
        {
            var name = $"Cadenza_ImportApproval_{Guid.NewGuid():N}";
            var fixture = new ImportFixture(
                $@"Server=(localdb)\MSSQLLocalDB;Database={name};Trusted_Connection=True;Encrypt=False",
                Path.Combine(Path.GetTempPath(), $"{name}.cadenza.json"));
            try
            {
                await fixture.SeedAsync(cancellationToken);
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        public ContextFactory CreateFactory(
            bool retry = false, IInterceptor? interceptor = null, Action? beforeCreate = null)
        {
            var builder = new DbContextOptionsBuilder<CadenzaDbContext>()
                .UseSqlServer(connectionString, options =>
                {
                    if (retry)
                    {
                        options.EnableRetryOnFailure(maxRetryCount: 4, maxRetryDelay: TimeSpan.FromMilliseconds(50),
                            errorNumbersToAdd: null);
                    }
                });
            if (interceptor is not null)
            {
                builder.AddInterceptors(interceptor);
            }

            return new ContextFactory(builder.Options, beforeCreate);
        }

        public Task<CadenzaIncrementalImportApproval> PrepareAsync(CancellationToken cancellationToken) =>
            Service.PrepareIncrementalImportAsync(BackupPath, Guid.NewGuid(), cancellationToken);

        public async Task VerifyInitialStateAsync(
            CancellationToken token, string expectedTrackTitle = "Old track", int expectedPhysicalIndex = 1)
        {
            await using var dbContext = Factory.CreateDbContext();
            (await dbContext.Discs.SingleAsync(token)).Title.Should().Be("Old disc");
            (await dbContext.Tracks.SingleAsync(token)).Title.Should().Be(expectedTrackTitle);
            var file = await dbContext.AudioFileLocations.SingleAsync(token);
            file.RelativeFilePath.Should().Be("01 - Old.flac");
            file.PhysicalTrackIndex.Should().Be(expectedPhysicalIndex);
            file.Status.Should().Be(AudioLocationStatus.Known);
            (await dbContext.IncrementalImportReceipts.CountAsync(token)).Should().Be(0);
        }

        public async Task VerifyCommittedAsync(CadenzaIncrementalImportApproval approval, CancellationToken token)
        {
            await using var dbContext = Factory.CreateDbContext();
            (await dbContext.Discs.SingleAsync(token)).Title.Should().Be("Updated disc");
            var tracks = await dbContext.Tracks.OrderBy(track => track.TrackIndex).ToArrayAsync(token);
            tracks.Select(track => track.Title).Should().Equal("Updated track", "New track");
            tracks.Should().OnlyContain(track => track.LastModified == Baseline.AddDays(1));
            var files = await dbContext.AudioFileLocations.OrderBy(file => file.Id).ToArrayAsync(token);
            files.Select(file => (file.RelativeFilePath, file.Status)).Should().Equal(
                ("01 - Old.flac", AudioLocationStatus.Stale), ("01 - New.flac", AudioLocationStatus.Unverified));
            var receipt = await dbContext.IncrementalImportReceipts.SingleAsync(token);
            receipt.OperationId.Should().Be(approval.OperationId);
            receipt.PlanSignature.Should().HaveLength(64);
            receipt.ToResult().Should().Be(approval.Summary);
        }

        public async ValueTask DisposeAsync()
        {
            File.Delete(BackupPath);
            await using var dbContext = Factory.CreateDbContext();
            await dbContext.Database.EnsureDeletedAsync(CancellationToken.None);
        }

        private async Task SeedAsync(CancellationToken token)
        {
            await using var dbContext = Factory.CreateDbContext();
            await dbContext.Database.EnsureCreatedAsync(token);
            var root = await dbContext.AudioStorageRoots.SingleAsync(candidate => candidate.Key == RootKey, token);
            var disc = new Disc
            {
                DiscIndex = 42, Title = "Old disc", LastModified = Baseline
            };
            var existingTrack = new Track
            {
                TrackIndex = 1, Title = "Old track", Genre = TrackGenre.Classical,
                Composer = "Composer", LastModified = Baseline
            };
            disc.Tracks.Add(existingTrack);
            var folder = new DiscFolderLocationEntity
            {
                Disc = disc, ObservedDiscIndex = 42, AudioStorageRoot = root,
                RelativeFolderPath = FolderPath, RelativeFolderPathKey = AudioPathKey.Create(FolderPath),
                NamingFormat = AudioFolderNamingFormat.TrailingHash, Status = AudioLocationStatus.Known
            };
            folder.AudioFiles.Add(new AudioFileLocationEntity
            {
                RelativeFilePath = "01 - Old.flac", RelativeFilePathKey = AudioPathKey.Create("01 - Old.flac"),
                PhysicalTrackIndex = 1, Status = AudioLocationStatus.Known
            });
            dbContext.DiscFolderLocations.Add(folder);
            await dbContext.SaveChangesAsync(token);

            var newer = Baseline.AddDays(1);
            var document = new CadenzaBackupDocument(
                7, newer, "Cadenza", null, 43,
                [new CadenzaBackupDisc(42, "Updated disc", "", null, nameof(DiscMedia.CD),
                    null, null, null, null, null, nameof(DiscQuality.Good), "", newer,
                    [
                        SourceTrack(1, "Updated track", newer, existingTrack.PortableId),
                        SourceTrack(2, "New track", newer, Guid.NewGuid())
                    ], disc.PortableId)],
                [new CadenzaBackupStorageRoot(root.Key, root.DisplayName, root.RootPath, root.Role.ToString(), 0, true)],
                [new CadenzaBackupDiscLocation(42, 42, root.Key, FolderPath, null,
                    nameof(AudioFolderNamingFormat.TrailingHash), nameof(AudioLocationStatus.Known), newer, newer)],
                [new CadenzaBackupAudioFileLocation(1, root.Key, FolderPath, "01 - New.flac",
                    nameof(AudioLocationStatus.Known), newer, newer)]);
            await using var stream = File.Create(BackupPath);
            await JsonSerializer.SerializeAsync(stream, document, cancellationToken: token);
        }

        private static CadenzaBackupTrack SourceTrack(int index, string title, DateTime modified, Guid portableId) =>
            new(index, nameof(TrackGenre.Classical), "Composer", null, title, null, null, null, null, "", modified, portableId);
    }

    // Counts contexts and can change fixture state before a retry reads the catalog again.
    private sealed class ContextFactory(DbContextOptions<CadenzaDbContext> options, Action? beforeCreate = null)
        : IDbContextFactory<CadenzaDbContext>
    {
        private int createdContextCount;
        public int CreatedContextCount => Volatile.Read(ref createdContextCount);

        public CadenzaDbContext CreateDbContext()
        {
            beforeCreate?.Invoke();
            Interlocked.Increment(ref createdContextCount);
            return new CadenzaDbContext(options);
        }
    }

    // Injects a fault around a real transaction commit to exercise rollback, replay, or durable confirmation.
    private sealed class CommitInterruption(
        bool afterCommit, Action? onFailure = null, bool useNonRetryingError = false) : DbTransactionInterceptor
    {
        private int failures;
        public int FailureCount => Volatile.Read(ref failures);

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (!afterCommit)
            {
                InterruptOnce();
            }

            return ValueTask.FromResult(result);
        }

        // Simulates a lost acknowledgement only for scenarios that successfully reached the commit.
        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (afterCommit)
            {
                InterruptOnce();
            }

            return Task.CompletedTask;
        }

        private void InterruptOnce()
        {
            if (Interlocked.CompareExchange(ref failures, 1, 0) == 0)
            {
                onFailure?.Invoke();
                if (useNonRetryingError)
                {
                    throw new InvalidOperationException("Simulated acknowledgement loss outside the normal retry policy.");
                }

                throw new TimeoutException("Simulated interruption at the SQL commit boundary.");
            }
        }
    }
}
