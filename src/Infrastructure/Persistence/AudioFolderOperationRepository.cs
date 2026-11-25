using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Infrastructure.Filesystem;

namespace Cadenza.Infrastructure.Persistence;

// Persists folder rename progress and atomically reconciles inventory for verified journal entries.
public sealed class AudioFolderOperationRepository : IAudioFolderOperationRepository
{
    private readonly IDbContextFactory<CadenzaDbContext> dbContextFactory;

    public AudioFolderOperationRepository(IDbContextFactory<CadenzaDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    // Writes the prepared operation and approved entries before the filesystem mutation may begin.
    public Task CreateAsync(
        AudioFolderOperationJournal operation,
        CancellationToken cancellationToken = default) =>
        DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => CreateAttemptAsync(dbContext, operation, cancellationToken),
            cancellationToken);

    // Reads a complete persisted operation for status, verification, or reverse planning.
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

    // Loads journal entries that can still require physical verification at startup.
    public async Task<IReadOnlyCollection<AudioFolderOperationJournal>> LoadIncompleteAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var entities = await IncompleteOperations(dbContext)
            .AsNoTracking()
            .Include(operation => operation.Entries)
            .OrderBy(operation => operation.CreatedAtUtc)
            .ToArrayAsync(cancellationToken);
        return entities.Select(ToModel).ToArray();
    }

    // Answers the admission check without loading complete journal payloads.
    public async Task<bool> HasIncompleteAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await IncompleteOperations(dbContext).AnyAsync(cancellationToken);
    }

    private static IQueryable<AudioFolderOperationEntity> IncompleteOperations(CadenzaDbContext dbContext) =>
        dbContext.AudioFolderOperations.Where(operation =>
            operation.State == AudioFolderOperationState.Prepared
            || operation.State == AudioFolderOperationState.Running
            || operation.State == AudioFolderOperationState.Interrupted);

    // Records the batch transition and preserves its final error and timestamps.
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

    // Records the last durable step of a move so interrupted execution can be recovered.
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

    // Marks the entry verified in the same SQL operation that moves its retained path evidence.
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
        CadenzaDbContext dbContext,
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
        CadenzaDbContext dbContext,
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
        CadenzaDbContext dbContext,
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

    // Updates the location inventory and verified journal state under the same transaction.
    private static async Task CompleteEntryAndReconcileAttemptAsync(
        CadenzaDbContext dbContext,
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
        var root = await dbContext.AudioStorageRoots.SingleOrDefaultAsync(
            candidate => candidate.Key == entry.RootKey,
            cancellationToken);
        if (root is null || !root.IsEnabled
            || !AudioStorageRootBinding.MatchesJournaledPath(root.RootPath, entry.SourceRelativePath, entry.SourcePath)
            || !AudioStorageRootBinding.MatchesJournaledPath(root.RootPath, entry.TargetRelativePath, entry.TargetPath))
        {
            throw new AudioFolderReconciliationConflictException(
                "The journaled root binding changed. Restore access to the original root before recovering the rename.");
        }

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
            throw new AudioFolderReconciliationConflictException("Both source and target SQL folder observations exist.");
        }

        var location = locations.SingleOrDefault()
            ?? throw new AudioFolderReconciliationConflictException("The journaled SQL folder observation was not found.");
        if (location.ObservedDiscIndex != entry.ObservedDiscIndex
            || location.DiscId != entry.CatalogDiscId
            || (entry.CatalogDiscId is int discId && !await dbContext.Discs.AnyAsync(
                disc => disc.Id == discId && disc.DiscIndex == entry.ObservedDiscIndex,
                cancellationToken)))
        {
            throw new AudioFolderReconciliationConflictException("The SQL folder identity changed after preview.");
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
