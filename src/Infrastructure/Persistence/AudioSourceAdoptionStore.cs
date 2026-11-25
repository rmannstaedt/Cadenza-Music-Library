using System.Data;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Records the catalog's origin before migrations and adopts the former intake under the filepath lock.
public sealed class AudioSourceAdoptionStore(IDbContextFactory<CadenzaDbContext> factory) : IAudioSourceAdoption
{
    private const string ReadState = """
        SELECT [IsFreshCatalog], [Completed], [ReviewPath], [Warning]
        FROM [dbo].[CadenzaAudioSourceAdoption] WHERE [Id] = 1
        """;

    // Called under migration admission before historical schema migrations can insert placeholder roots.
    internal static async Task<bool> RecordOriginAsync(CadenzaDbContext context, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlRawAsync("""
            IF OBJECT_ID(N'dbo.CadenzaAudioSourceAdoption', N'U') IS NULL
                CREATE TABLE [dbo].[CadenzaAudioSourceAdoption]
                (
                    [Id] tinyint NOT NULL PRIMARY KEY CHECK ([Id] = 1),
                    [IsFreshCatalog] bit NOT NULL,
                    [Completed] bit NOT NULL,
                    [ReviewPath] nvarchar(450) NULL,
                    [Warning] nvarchar(1024) NULL
                );
            IF NOT EXISTS (SELECT 1 FROM [dbo].[CadenzaAudioSourceAdoption] WHERE [Id] = 1)
                INSERT INTO [dbo].[CadenzaAudioSourceAdoption] ([Id], [IsFreshCatalog], [Completed])
                VALUES (1, CASE WHEN OBJECT_ID(N'dbo.Discs', N'U') IS NULL THEN 1 ELSE 0 END, 0);
            """, cancellationToken);
        var state = await context.Database.SqlQueryRaw<AudioSourceAdoptionState>(ReadState).SingleAsync(cancellationToken);
        return state is { IsFreshCatalog: true, Completed: false };
    }

    // A fresh database starts without historical placeholder paths, including for maintenance entry points.
    internal static async Task CompleteFreshCatalogAsync(CadenzaDbContext context, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await AudioLocationSqlLock.AcquireAsync(context, "Exclusive", cancellationToken);
        var state = await context.Database.SqlQueryRaw<AudioSourceAdoptionState>(ReadState).SingleAsync(cancellationToken);
        if (state is { IsFreshCatalog: true, Completed: false })
        {
            await DisablePlaceholderRootsAsync(context, cancellationToken);
            await CompleteAsync(context, null, null, cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public Task<AudioSourceAdoptionResult> AdoptAsync(string? legacyStagingBasePath, CancellationToken cancellationToken) =>
        DbContextRetryExecutor.ExecuteAsync(factory, async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await AudioLocationSqlLock.AcquireAsync(context, "Exclusive", cancellationToken);
            var state = await context.Database.SqlQueryRaw<AudioSourceAdoptionState>(ReadState).SingleAsync(cancellationToken);
            var rows = await GenreSourceRows.Query(context).ToArrayAsync(cancellationToken);
            var bindings = ToBindings(rows);
            var warning = state.Warning;
            var reviewPath = state.ReviewPath;
            if (!state.Completed)
            {
                if (state.IsFreshCatalog)
                {
                    await DisablePlaceholderRootsAsync(context, cancellationToken);
                }
                else
                {
                    (reviewPath, warning) = await AdoptLegacyIntakeAsync(context, rows, bindings, legacyStagingBasePath, cancellationToken);
                }

                await CompleteAsync(context, reviewPath, warning, cancellationToken);
                bindings = ToBindings(await GenreSourceRows.Query(context).ToArrayAsync(cancellationToken));
            }
            await transaction.CommitAsync(cancellationToken);

            var review = warning is null ? null : new AudioSourceReview(warning, reviewPath);
            if (review?.IsResolved(bindings.Where(binding => binding.IsEnabled).Select(binding => binding.Root)) == true)
            {
                review = null;
            }
            return new AudioSourceAdoptionResult(bindings, review);
        }, cancellationToken);

    private static async Task<(string? ReviewPath, string? Warning)> AdoptLegacyIntakeAsync(
        CadenzaDbContext context, GenreSourceRows.Row[] rows, IReadOnlyList<AudioStorageBinding> bindings,
        string? requestedBase, CancellationToken cancellationToken)
    {
        var inherited = bindings.Where(binding => binding.Root.Role == AudioStorageRootRole.Staging
                && binding.Root.LegacyFolderName is not null).ToArray();
        var effective = inherited.Where(binding => binding.IsEnabled)
            .Select(binding => AudioGenreStorageCatalog.GetGenreBasePath(binding.Root))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (effective.Length > 1 || effective is [null])
        {
            return (null, "The former NEW intake could not be identified from the saved folders. Review NEW sources in Manage Genres.");
        }

        var legacyBase = effective.SingleOrDefault();
        if (legacyBase is null)
        {
            if (string.IsNullOrWhiteSpace(requestedBase))
            {
                return (null, null);
            }
            if (!AudioStorageRootBinding.TryNormalizeAbsolutePath(requestedBase, out legacyBase))
            {
                return (null, "The former NEW intake setting has an invalid path. Choose its folder in Manage Genres.");
            }
        }

        if (!AudioStorageRootBinding.TryNormalizeAbsolutePath(Path.Combine(legacyBase!, "-incoming-"), out var intake)
            || intake.Length > 450)
        {
            return (null, "The former NEW intake path cannot be used. Choose its folder in Manage Genres.");
        }

        var activeOwner = bindings.FirstOrDefault(binding => binding.IsEnabled && PathsMatch(binding.Root.RootPath, intake));
        if (activeOwner is not null)
        {
            return activeOwner.Root.Role == AudioStorageRootRole.Staging
                ? (null, null)
                : (intake, $"The former NEW intake '{intake}' is assigned to {AudioGenreStorageCatalog.GetTierName(activeOwner.Root.Role)}. Review its tier in Manage Genres.");
        }

        if (effective.Length == 0 && inherited.Length > 0)
        {
            var retiredGenres = (await context.Genres.AsNoTracking().Where(genre => genre.IsRetired)
                .Select(genre => genre.Key).ToArrayAsync(cancellationToken)).ToHashSet();
            if (inherited.Any(binding => binding.Root.GenreKey is not { } genre || !retiredGenres.Contains(genre)))
            {
                return (intake, $"The saved NEW intake '{intake}' was not backed by an active legacy setting. Review the folder in Manage Genres.");
            }
        }

        context.AudioStorageRoots.Add(new AudioStorageRootEntity
        {
            Key = $"source-{Guid.NewGuid():N}",
            DisplayName = AudioGenreStorageCatalog.GetTierName(AudioStorageRootRole.Staging),
            RootPath = intake,
            Role = AudioStorageRootRole.Staging,
            PreferencePriority = 2,
            IsEnabled = true
        });
        await NestedSourceObservations.MarkStaleAsync(context, [intake], rows.Where(row => row.Root.IsEnabled)
            .Select(row => row.Root).ToArray(), cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        return (null, null);
    }

    private static Task<int> DisablePlaceholderRootsAsync(CadenzaDbContext context, CancellationToken cancellationToken)
    {
        var keys = AudioStorageRootSeeds.Create().Select(root => root.Key).ToArray();
        return context.AudioStorageRoots.Where(root => root.IsEnabled && keys.Contains(root.Key))
            .ExecuteUpdateAsync(update => update.SetProperty(root => root.IsEnabled, false), cancellationToken);
    }

    private static Task<int> CompleteAsync(CadenzaDbContext context, string? path, string? warning, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"""
            UPDATE [dbo].[CadenzaAudioSourceAdoption] SET [Completed] = 1, [ReviewPath] = {path}, [Warning] = {warning}
            WHERE [Id] = 1
            """, cancellationToken);

    private static IReadOnlyList<AudioStorageBinding> ToBindings(GenreSourceRows.Row[] rows)
    {
        var bindings = rows.Select(row => new AudioStorageBinding(row.ToModel(), row.Root.IsEnabled)).ToArray();
        AudioStorageRootSynchronizer.EnsureValidConfiguration(bindings.Where(binding => binding.IsEnabled)
            .Select(binding => binding.Root).ToArray());
        return bindings;
    }

    private static bool PathsMatch(string path, string expected) =>
        AudioStorageRootBinding.TryNormalizeAbsolutePath(path, out var normalized)
        && normalized.Equals(expected, StringComparison.OrdinalIgnoreCase);

    // Captures the pre-migration origin and the outcome stored with adoption.
    private sealed class AudioSourceAdoptionState
    {
        public bool IsFreshCatalog { get; init; }
        public bool Completed { get; init; }
        public string? ReviewPath { get; init; }
        public string? Warning { get; init; }
    }
}
