using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Infrastructure.Filesystem;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class AudioFolderOperationRepository : IAudioFolderOperationRepository
{
    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;

    public AudioFolderOperationRepository(IDbContextFactory<MusicLibraryDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    public Task CreateAsync(
        AudioFolderOperationJournal operation,
        CancellationToken cancellationToken = default) =>
        DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => CreateAttemptAsync(dbContext, operation, cancellationToken),
            cancellationToken);

    public async Task<AudioFolderOperationJournal?> LoadAsync(
        Guid operationId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var entity = await dbContext.AudioFolderOperations
            .AsNoTracking()
            .Include(operation => operation.Entries)
            .SingleOrDefaultAsync(operation => operation.Id == operationId, cancellationToken);
        return entity is null ? null : ToModel(entity);
    }

    public async Task<IReadOnlyCollection<AudioFolderOperationJournal>> LoadIncompleteAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var entities = await dbContext.AudioFolderOperations
            .AsNoTracking()
            .Include(operation => operation.Entries)
            .Where(operation => operation.State == AudioFolderOperationState.Prepared
                || operation.State == AudioFolderOperationState.Running
                || operation.State == AudioFolderOperationState.Interrupted)
            .OrderBy(operation => operation.CreatedAtUtc)
            .ToArrayAsync(cancellationToken);
        return entities.Select(ToModel).ToArray();
    }

    public Task SetOperationStateAsync(
        Guid operationId,
        AudioFolderOperationState state,
        DateTime changedAtUtc,
        string? error = null,
        CancellationToken cancellationToken = default) =>
        DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => SetOperationStateAttemptAsync(
                dbContext,
                operationId,
                state,
                changedAtUtc,
                error,
                cancellationToken),
            cancellationToken);

    public Task SetEntryStateAsync(
        Guid operationId,
        string entryId,
        AudioFolderOperationEntryState state,
        DateTime changedAtUtc,
        string? error = null,
        CancellationToken cancellationToken = default) =>
        DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => SetEntryStateAttemptAsync(
                dbContext,
                operationId,
                entryId,
                state,
                changedAtUtc,
                error,
                cancellationToken),
            cancellationToken);

    public Task CompleteEntryAndReconcileAsync(
        Guid operationId,
        string entryId,
        DateTime verifiedAtUtc,
        bool recovered,
        CancellationToken cancellationToken = default) =>
        DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => CompleteEntryAndReconcileAttemptAsync(
                dbContext,
                operationId,
                entryId,
                verifiedAtUtc,
                recovered,
                cancellationToken),
            cancellationToken);

    private static async Task CreateAttemptAsync(
        MusicLibraryDbContext dbContext,
        AudioFolderOperationJournal operation,
        CancellationToken cancellationToken)
    {
        if (await dbContext.AudioFolderOperations.AnyAsync(
                candidate => candidate.Id == operation.OperationId,
                cancellationToken))
        {
            return;
        }

        var entity = new AudioFolderOperationEntity
        {
            Id = operation.OperationId,
            PlanId = operation.PlanId,
            ReverseOfOperationId = operation.ReverseOfOperationId,
            Target = operation.Target,
            State = operation.State,
            CreatedAtUtc = operation.CreatedAtUtc,
            StartedAtUtc = operation.StartedAtUtc,
            CompletedAtUtc = operation.CompletedAtUtc,
            Error = operation.Error
        };
        foreach (var entry in operation.Entries)
        {
            entity.Entries.Add(new AudioFolderOperationEntryEntity
            {
                EntryId = entry.EntryId,
                Sequence = entry.Sequence,
                RootKey = entry.RootKey,
                CatalogDiscId = entry.CatalogDiscId,
                ObservedDiscIndex = entry.ObservedDiscIndex,
                SourceRelativePath = entry.SourceRelativePath,
                TargetRelativePath = entry.TargetRelativePath,
                SourcePath = entry.SourcePath,
                TargetPath = entry.TargetPath,
                TargetNamingFormat = entry.TargetNamingFormat,
                InventoryFingerprint = entry.InventoryFingerprint,
                PhysicalFilePathsJson = JsonSerializer.Serialize(entry.PhysicalFilePaths),
                State = entry.State,
                StartedAtUtc = entry.StartedAtUtc,
                CompletedAtUtc = entry.CompletedAtUtc,
                Error = entry.Error,
                Recovered = entry.Recovered
            });
        }

        dbContext.AudioFolderOperations.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task SetOperationStateAttemptAsync(
        MusicLibraryDbContext dbContext,
        Guid operationId,
        AudioFolderOperationState state,
        DateTime changedAtUtc,
        string? error,
        CancellationToken cancellationToken)
    {
        var operation = await dbContext.AudioFolderOperations.SingleAsync(
            candidate => candidate.Id == operationId,
            cancellationToken);
        operation.State = state;
        operation.Error = error;
        if (state == AudioFolderOperationState.Running)
        {
            operation.StartedAtUtc ??= changedAtUtc;
        }

        if (state is AudioFolderOperationState.Completed or AudioFolderOperationState.Failed)
        {
            operation.CompletedAtUtc = changedAtUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task SetEntryStateAttemptAsync(
        MusicLibraryDbContext dbContext,
        Guid operationId,
        string entryId,
        AudioFolderOperationEntryState state,
        DateTime changedAtUtc,
        string? error,
        CancellationToken cancellationToken)
    {
        var entry = await dbContext.AudioFolderOperationEntries.SingleAsync(
            candidate => candidate.AudioFolderOperationId == operationId
                && candidate.EntryId == entryId,
            cancellationToken);
        entry.State = state;
        entry.Error = error;
        if (state == AudioFolderOperationEntryState.Started)
        {
            entry.StartedAtUtc ??= changedAtUtc;
        }

        if (state is AudioFolderOperationEntryState.Completed
            or AudioFolderOperationEntryState.Failed
            or AudioFolderOperationEntryState.NotStarted)
        {
            entry.CompletedAtUtc = changedAtUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task CompleteEntryAndReconcileAttemptAsync(
        MusicLibraryDbContext dbContext,
        Guid operationId,
        string entryId,
        DateTime verifiedAtUtc,
        bool recovered,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var entry = await dbContext.AudioFolderOperationEntries.SingleAsync(
            candidate => candidate.AudioFolderOperationId == operationId
                && candidate.EntryId == entryId,
            cancellationToken);
        var root = await dbContext.AudioStorageRoots.SingleAsync(
            candidate => candidate.Key == entry.RootKey,
            cancellationToken);
        var sourceKey = AudioPathKey.Create(entry.SourceRelativePath);
        var targetKey = AudioPathKey.Create(entry.TargetRelativePath);
        var locations = await dbContext.DiscFolderLocations
            .Where(location => location.AudioStorageRootId == root.Id
                && (location.RelativeFolderPathKey == sourceKey
                    || location.RelativeFolderPathKey == targetKey))
            .Include(location => location.AudioFiles)
            .ToArrayAsync(cancellationToken);
        if (locations.Length > 1)
        {
            throw new InvalidOperationException("Both source and target SQL folder observations exist.");
        }

        var location = locations.SingleOrDefault()
            ?? throw new InvalidOperationException("The journaled SQL folder observation was not found.");
        if (location.ObservedDiscIndex != entry.ObservedDiscIndex
            || location.DiscId != entry.CatalogDiscId)
        {
            throw new InvalidOperationException("The SQL folder identity changed after preview.");
        }

        location.RelativeFolderPath = entry.TargetRelativePath;
        location.RelativeFolderPathKey = targetKey;
        location.NamingFormat = entry.TargetNamingFormat;
        location.Status = AudioLocationStatus.Known;
        location.LastSeenUtc = verifiedAtUtc;
        location.LastVerifiedUtc = verifiedAtUtc;
        foreach (var file in location.AudioFiles)
        {
            file.Status = AudioLocationStatus.Known;
            file.LastSeenUtc = verifiedAtUtc;
            file.LastVerifiedUtc = verifiedAtUtc;
        }

        entry.State = AudioFolderOperationEntryState.Completed;
        entry.StartedAtUtc ??= verifiedAtUtc;
        entry.CompletedAtUtc = verifiedAtUtc;
        entry.Error = null;
        entry.Recovered = recovered;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static AudioFolderOperationJournal ToModel(AudioFolderOperationEntity entity) =>
        new(
            entity.Id,
            entity.PlanId,
            entity.ReverseOfOperationId,
            entity.Target,
            entity.State,
            entity.CreatedAtUtc,
            entity.StartedAtUtc,
            entity.CompletedAtUtc,
            entity.Error,
            entity.Entries
                .OrderBy(entry => entry.Sequence)
                .Select(entry => new AudioFolderOperationJournalEntry(
                    entry.EntryId,
                    entry.Sequence,
                    entry.RootKey,
                    entry.CatalogDiscId,
                    entry.ObservedDiscIndex,
                    entry.SourceRelativePath,
                    entry.TargetRelativePath,
                    entry.SourcePath,
                    entry.TargetPath,
                    entry.TargetNamingFormat,
                    entry.InventoryFingerprint,
                    JsonSerializer.Deserialize<string[]>(entry.PhysicalFilePathsJson) ?? [],
                    entry.State,
                    entry.StartedAtUtc,
                    entry.CompletedAtUtc,
                    entry.Error,
                    entry.Recovered))
                .ToArray());
}
