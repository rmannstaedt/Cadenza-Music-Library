using System.Globalization;
using System.Text.Json.Nodes;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Tests;

// Exercises the saved positions across catalog writes and fresh database contexts.
public sealed class MusicIndexTrackPositionTests
{
    [Fact]
    public async Task Track_save_reorders_siblings_and_a_failed_position_write_rolls_back_the_edit()
    {
        var token = TestContext.Current.CancellationToken;
        var gridCulture = CultureInfo.GetCultureInfo(CultureInfo.CurrentCulture.Name == "en-US" ? "da-DK" : "en-US");
        var factory = NewCatalog(gridCulture);
        await using var setup = factory.CreateDbContext();
        try
        {
            await setup.Database.EnsureCreatedAsync(token);
            var writer = new DiscRepository(factory);
            var disc = await writer.AddDiscAsync(CreateDisc(), token);
            var first = disc.Tracks.Single(track => track.TrackIndex == 1);
            var second = disc.Tracks.Single(track => track.TrackIndex == 2);
            (await ReadPositionsAsync(factory, token)).Select(row => row.TrackId).Should().Equal(second.Id, first.Id);

            first.Title = "Sonata no. 1";
            var saved = await writer.UpdateTrackAsync(disc.Id, first, token);
            var reordered = await ReadPositionsAsync(factory, token);
            reordered.Select(row => row.TrackId).Should().Equal(first.Id, second.Id);
            reordered.Select(row => row.TrackLastModified).Should().Equal(saved.LastModified, second.LastModified);
            reordered.Should().OnlyContain(row => row.OrderVersion.SequenceEqual(MusicIndexDisplayOrder.CreateVersion(gridCulture)));

            await setup.Database.ExecuteSqlRawAsync(
                "ALTER TABLE dbo.MusicIndexTrackPositions WITH NOCHECK ADD CONSTRAINT CK_TestRejectPositions CHECK (DisplayPosition = 0);",
                token);
            first.Title = "Sonata no. 20";
            var save = () => writer.UpdateTrackAsync(disc.Id, first, token);
            await save.Should().ThrowAsync<SqlException>();

            await using var reopened = factory.CreateDbContext();
            var persisted = await reopened.Tracks.AsNoTracking().SingleAsync(track => track.Id == first.Id, token);
            persisted.Title.Should().Be(saved.Title);
            persisted.LastModified.Should().Be(saved.LastModified);
            (await ReadPositionsAsync(factory, token)).Select(row => row.TrackId).Should().Equal(first.Id, second.Id);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_culture_rebuild_preserves_the_native_backup_and_restore_recreates_positions()
    {
        var token = TestContext.Current.CancellationToken;
        var factory = NewCatalog();
        var original = Path.Combine(Path.GetTempPath(), $"CadenzaOriginal-{Guid.NewGuid():N}.cadenza.json");
        var rebuilt = Path.Combine(Path.GetTempPath(), $"CadenzaRebuilt-{Guid.NewGuid():N}.cadenza.json");
        await using var setup = factory.CreateDbContext();
        try
        {
            await setup.Database.EnsureCreatedAsync(token);
            var disc = await new DiscRepository(factory).AddDiscAsync(CreateDisc(), token);
            var service = new CadenzaBackupService(factory);
            await service.ExportAsync(original, token);

            var culture = CultureInfo.GetCultureInfo(CultureInfo.CurrentCulture.Name == "da-DK" ? "en-US" : "da-DK");
            await new MusicIndexTrackPositionStore(factory).RebuildMissingAsync(culture, token);
            var rebuiltPositions = await ReadPositionsAsync(factory, token);
            rebuiltPositions.Should().HaveCount(2).And.OnlyContain(row =>
                row.OrderVersion.SequenceEqual(MusicIndexDisplayOrder.CreateVersion(culture)));
            await service.ExportAsync(rebuilt, token);
            var beforeJson = JsonNode.Parse(await File.ReadAllTextAsync(original, token))!.AsObject();
            var afterJson = JsonNode.Parse(await File.ReadAllTextAsync(rebuilt, token))!.AsObject();
            beforeJson.Remove("exportedAtUtc");
            afterJson.Remove("exportedAtUtc");
            JsonNode.DeepEquals(beforeJson, afterJson).Should().BeTrue();

            await service.ReplaceFromBackupAsync(original, token);
            await using var restored = factory.CreateDbContext();
            var tracks = await restored.Tracks.AsNoTracking().OrderBy(track => track.TrackIndex).ToArrayAsync(token);
            tracks.Select(track => (track.PortableId, track.LastModified)).Should().Equal(disc.Tracks
                .OrderBy(track => track.TrackIndex).Select(track => (track.PortableId, track.LastModified)));
            (await ReadPositionsAsync(factory, token)).Select(row => row.TrackId).Should().Equal(tracks[1].Id, tracks[0].Id);
        }
        finally
        {
            File.Delete(original);
            File.Delete(rebuilt);
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Index_read_uses_saved_positions_and_falls_back_to_catalog_sequence_when_a_position_is_stale()
    {
        var token = TestContext.Current.CancellationToken;
        var factory = NewCatalog();
        await using var setup = factory.CreateDbContext();
        try
        {
            await setup.Database.EnsureCreatedAsync(token);
            var writer = new DiscRepository(factory);
            var disc = await writer.AddDiscAsync(CreateDisc(), token);
            var catalogSequence = disc.Tracks.OrderBy(track => track.TrackIndex).Select(track => (int?)track.Id).ToArray();
            var culture = CultureInfo.CurrentCulture;
            var query = new CadenzaQueryService(writer, new EfCoreLibraryViewRowSource(factory));

            var ranked = await ReadIndexAsync();
            ranked!.OrderVersion.Should().Equal(MusicIndexDisplayOrder.CreateVersion(culture));
            ranked.Rows.Select(row => row.TrackId).Should().Equal(catalogSequence.Reverse());

            var changed = await setup.Tracks.SingleAsync(track => track.TrackIndex == 2, token);
            changed.Title = "Sonata no. 20";
            await setup.SaveChangesAsync(token);
            var fallback = await ReadIndexAsync();
            fallback!.OrderVersion.Should().BeNull();
            fallback.Rows.Select(row => row.TrackId).Should().Equal(catalogSequence);
            fallback.Rows.Last().Title.Should().Be(changed.Title);

            await new MusicIndexTrackPositionStore(factory).RebuildMissingAsync(culture, token);
            var restored = await ReadIndexAsync();
            restored!.OrderVersion.Should().Equal(MusicIndexDisplayOrder.CreateVersion(culture));
            restored.Rows.Should().Equal(fallback.Rows);

            Task<MusicIndexRows?> ReadIndexAsync() => query.TryLoadMusicIndexAsync(
                null, LibraryViewMode.AllDiscs, "index", null, LibraryDataScope.All, culture, token);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Distinct_group_labels_that_compare_equal_keep_the_normal_view_sort()
    {
        var token = TestContext.Current.CancellationToken;
        var factory = NewCatalog();
        await using var context = factory.CreateDbContext();
        try
        {
            await context.Database.EnsureCreatedAsync(token);
            var culture = CultureInfo.InvariantCulture;
            const string equivalentHeading = "Bach\u00ad";
            StringComparer.Create(culture, ignoreCase: false).Equals("Bach", equivalentHeading).Should().BeTrue();
            var disc = CreateDisc();
            disc.Tracks.Single(track => track.TrackIndex == 2).Composer = equivalentHeading;
            var writer = new DiscRepository(factory);
            await writer.AddDiscAsync(disc, token);
            await new MusicIndexTrackPositionStore(factory).RebuildMissingAsync(culture, token);

            var query = new CadenzaQueryService(writer, new EfCoreLibraryViewRowSource(factory));
            var result = await query.TryLoadMusicIndexAsync(null, LibraryViewMode.AllDiscs,
                "index", null, LibraryDataScope.All, culture, token);
            result!.OrderVersion.Should().BeNull();
            result.Rows.Select(row => row.Subcategory).Should().Equal("Bach", equivalentHeading);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private static Disc CreateDisc()
    {
        var disc = new Disc { DiscIndex = 73, Title = "Sonatas" };
        disc.Tracks.Add(new Track { TrackIndex = 1, Composer = "Bach", Genre = TrackGenre.Baroque, Title = "Sonata no. 10" });
        disc.Tracks.Add(new Track { TrackIndex = 2, Composer = "Bach", Genre = TrackGenre.Baroque, Title = "Sonata no. 2" });
        return disc;
    }

    private static PositionTestDatabase NewCatalog(CultureInfo? orderCulture = null)
    {
        var name = $"CadenzaPositions_{Guid.NewGuid():N}";
        return new PositionTestDatabase(new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={name};Trusted_Connection=True;Encrypt=False")
            .Options, orderCulture);
    }

    private static async Task<MusicIndexTrackPosition[]> ReadPositionsAsync(
        PositionTestDatabase factory, CancellationToken token)
    {
        await using var context = factory.CreateDbContext();
        return await context.MusicIndexTrackPositions.AsNoTracking().OrderBy(row => row.DisplayPosition).ToArrayAsync(token);
    }

    // Each test owns its LocalDB catalog and opens a fresh context to observe committed state.
    private sealed class PositionTestDatabase(DbContextOptions<CadenzaDbContext> options, CultureInfo? orderCulture) : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options, orderCulture);
    }
}
