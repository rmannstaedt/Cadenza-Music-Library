using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using System.Data;
using System.Runtime.CompilerServices;

namespace Cadenza.Infrastructure.Persistence;

// Reads lean Music index inputs and retained tier evidence without building the complete catalog graph.
public sealed class EfCoreLibraryViewRowSource : ILibraryViewRowSource
{
    private readonly IDbContextFactory<CadenzaDbContext> dbContextFactory;

    public EfCoreLibraryViewRowSource(IDbContextFactory<CadenzaDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    // Streams detached track projections for the unfiltered index's baseline read path.
    public async IAsyncEnumerable<CatalogTrackRow> StreamIndexTrackRowsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = SelectIndexTrackRows(dbContext.Tracks.AsNoTracking());

        await foreach (var row in query
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken)
            .ConfigureAwait(false))
        {
            yield return row;
        }
    }

    // Chooses a coherent scoped or complete-catalog read and includes saved-order evidence when requested.
    public async Task<ScopedIndexInputs?> LoadScopedIndexInputsAsync(
        LibraryDataScope scope,
        byte[]? orderVersion = null,
        CancellationToken cancellationToken = default)
    {
        if (LibraryDataScopeClassifier.GetSelectedRootRole(scope) is not { } role)
        {
            return orderVersion is null ? null : await DbContextRetryExecutor.ExecuteAsync(dbContextFactory,
                context => ReadAllIndexInputsAsync(context, orderVersion, cancellationToken), cancellationToken);
        }

        return await DbContextRetryExecutor.ExecuteAsync(dbContextFactory,
            context => ReadScopedIndexInputsAsync(context, scope, role, orderVersion, cancellationToken), cancellationToken);
    }

    private static async Task<ScopedIndexInputs> ReadAllIndexInputsAsync(
        CadenzaDbContext dbContext,
        byte[] orderVersion,
        CancellationToken cancellationToken)
    {
        // A full-catalog read must see the tracks and their positions from one catalog state.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var rows = await MusicIndexPositionedTrackQuery.ReadAsync(
            dbContext, LibraryDataScope.All, null, orderVersion, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ScopedIndexInputs(rows, []);
    }

    // Reads eligible tracks and competing-tier file candidates under a single SQL view for Application matching.
    private static async Task<ScopedIndexInputs> ReadScopedIndexInputsAsync(
        CadenzaDbContext dbContext,
        LibraryDataScope scope,
        AudioStorageRootRole role,
        byte[]? orderVersion,
        CancellationToken cancellationToken)
    {
        // Keep the track rows and their filename evidence consistent through a scan or rebinding.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        await AudioLocationSqlLock.AcquireAsync(dbContext, "Shared", cancellationToken);

        var activeFolders = dbContext.DiscFolderLocations.AsNoTracking().Where(folder =>
            folder.DiscId.HasValue && folder.Status == AudioLocationStatus.Known && folder.AudioStorageRoot.IsEnabled);
        var selectedDiscIds = activeFolders.Where(folder => folder.AudioStorageRoot.Role == role)
            .Select(folder => folder.DiscId!.Value);
        var tracks = orderVersion is not null
            ? await MusicIndexPositionedTrackQuery.ReadAsync(dbContext, scope, role, orderVersion, cancellationToken)
            : await ReadScopedTracksAsync(dbContext, scope, activeFolders, selectedDiscIds, cancellationToken);

        var activeFiles =
            from file in dbContext.AudioFileLocations.AsNoTracking()
            join folder in activeFolders on file.DiscFolderLocationId equals folder.Id
            where file.Status == AudioLocationStatus.Known
            select new { DiscId = folder.DiscId!.Value, folder.AudioStorageRoot.Role, file.RelativeFilePath, file.PhysicalTrackIndex };
        var competingDiscIds = activeFiles.Where(file => file.Role != role).Select(file => file.DiscId);
        // A file can affect membership only on a selected disc with evidence in another tier.
        var files = await activeFiles
            .Where(file => selectedDiscIds.Contains(file.DiscId) && competingDiscIds.Contains(file.DiscId))
            .Select(file => new CatalogTierFileCandidate(file.DiscId, file.Role, file.RelativeFilePath, file.PhysicalTrackIndex))
            .ToArrayAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return new ScopedIndexInputs(tracks, files);
    }

    private static async Task<IReadOnlyList<CatalogTrackRow>> ReadScopedTracksAsync(
        CadenzaDbContext dbContext,
        LibraryDataScope scope,
        IQueryable<DiscFolderLocationEntity> activeFolders,
        IQueryable<int> selectedDiscIds,
        CancellationToken cancellationToken)
    {
        var allTracks = dbContext.Tracks.AsNoTracking();
        var activeDiscIds = activeFolders.Select(folder => folder.DiscId!.Value);
        var selectedTracks = scope == LibraryDataScope.New
            ? allTracks.Where(track => selectedDiscIds.Contains(track.DiscId) || !activeDiscIds.Contains(track.DiscId))
            : allTracks.Where(track => selectedDiscIds.Contains(track.DiscId));
        return await SelectIndexTrackRows(selectedTracks).ToArrayAsync(cancellationToken);
    }

    private static IQueryable<CatalogTrackRow> SelectIndexTrackRows(IQueryable<Track> tracks) => tracks
        .OrderBy(track => track.Disc.DiscIndex)
        .ThenBy(track => track.TrackIndex)
        .ThenBy(track => track.Id)
        .Select(track => new CatalogTrackRow(
            track.DiscId,
            track.Id,
            track.TrackIndex,
            track.Disc.DiscIndex,
            track.Disc.Title,
            track.Composer,
            track.Opus,
            track.Title,
            track.Conductor,
            track.Orchestra,
            track.PerformedBy,
            track.Genre));
}
