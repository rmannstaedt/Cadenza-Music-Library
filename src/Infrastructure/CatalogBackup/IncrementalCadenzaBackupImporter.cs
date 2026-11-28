using System.Collections.Frozen;
using System.Data;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

// Prepares and applies reviewed native increments with catalog and source evidence and a durable receipt.
internal sealed class IncrementalCadenzaBackupImporter(IDbContextFactory<CadenzaDbContext> dbContextFactory)
{
    // Reads a frozen backup payload and captures the catalog signature presented in the review.
    public async Task<CadenzaIncrementalImportApproval> PrepareAsync(
        string filePath,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var sourcePath = Path.GetFullPath(filePath);
        CadenzaBackupDocument document;
        string sourceDigest;
        await using (var stream = File.OpenRead(sourcePath))
        {
            sourceDigest = await GetDigestAsync(stream, cancellationToken);
            stream.Position = 0;
            document = Freeze(await CadenzaBackupService.ReadAndValidateDocumentAsync(
                stream, validateReplacementRows: false, cancellationToken));
        }

        return await DbContextRetryExecutor.ExecuteAsync<CadenzaIncrementalImportApproval>(
            dbContextFactory,
            async dbContext =>
            {
                var destination = CatalogAddress.Read(dbContext);
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, cancellationToken);
                await AudioLocationSqlLock.AcquireAsync(dbContext, "Shared", cancellationToken);
                var choices = FrozenSet<CadenzaLegacyImportMatch>.Empty;
                var (plan, _, addedGenres, signature) = await ReadPlanAsync(dbContext, document, sourceDigest, choices, cancellationToken);
                var approval = new Approval(operationId, Summarize(plan, addedGenres), Array.AsReadOnly(plan.Changes.ToArray()),
                    destination, sourcePath, sourceDigest, document, choices, signature);
                await transaction.CommitAsync(cancellationToken);
                return approval;
            },
            cancellationToken);
    }

    // Validates chosen legacy matches and prepares a new approval against current evidence.
    public async Task<CadenzaIncrementalImportApproval?> ReviewLegacyMatchesAsync(
        CadenzaIncrementalImportApproval preview,
        IReadOnlyCollection<CadenzaLegacyImportMatch> matches,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        if (preview is not Approval captured || captured.Document.FormatVersion >= 7)
        {
            throw new ArgumentException("A prepared legacy backup preview is required.", nameof(preview));
        }

        var choices = captured.ConfirmedLegacyMatches.Union(matches).ToFrozenSet();
        var reviewableMatches = captured.Changes.Select(change => change.LegacyMatch)
            .OfType<CadenzaLegacyImportMatch>()
            .Concat(captured.ConfirmedLegacyMatches).ToHashSet();
        if (!choices.IsSubsetOf(reviewableMatches))
        {
            throw new ArgumentException("The legacy matches must come from the displayed preview.", nameof(matches));
        }

        if (!await IsSourceCurrentAsync(captured, cancellationToken))
        {
            return null;
        }

        return await DbContextRetryExecutor.ExecuteAsync<CadenzaIncrementalImportApproval?>(
            dbContextFactory,
            async dbContext =>
            {
                if (CatalogAddress.Read(dbContext) != captured.Catalog)
                {
                    return null;
                }

                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, cancellationToken);
                await AudioLocationSqlLock.AcquireAsync(dbContext, "Shared", cancellationToken);
                string signature;
                try
                {
                    (_, _, _, signature) = await ReadPlanAsync(dbContext, captured.Document, captured.SourceDigest,
                        captured.ConfirmedLegacyMatches, cancellationToken);
                }
                catch (InvalidDataException)
                {
                    return null;
                }

                if (!string.Equals(signature, captured.Signature, StringComparison.Ordinal))
                {
                    return null;
                }

                var (plan, _, addedGenres, reviewedSignature) = await ReadPlanAsync(
                    dbContext, captured.Document, captured.SourceDigest, choices, cancellationToken);
                var approval = new Approval(operationId, Summarize(plan, addedGenres), Array.AsReadOnly(plan.Changes.ToArray()),
                    captured.Catalog, captured.SourcePath, captured.SourceDigest, captured.Document, choices, reviewedSignature);
                await transaction.CommitAsync(cancellationToken);
                return approval;
            },
            cancellationToken);
    }

    // Rebuilds the signed-off changes in the write attempt and uses the receipt to confirm an uncertain commit.
    public async Task<CadenzaIncrementalImportOutcome> ApplyAsync(
        CadenzaIncrementalImportApproval approval,
        CancellationToken cancellationToken)
    {
        if (approval is not Approval captured)
        {
            throw new ArgumentException("A prepared Cadenza backup preview is required.", nameof(approval));
        }

        var commitNeedsConfirmation = false;
        try
        {
            return await DbContextRetryExecutor.ExecuteAsync(
                dbContextFactory,
                async dbContext =>
                {
                    if (CatalogAddress.Read(dbContext) != captured.Catalog)
                    {
                        return Stale("The destination catalog has changed.");
                    }

                    await using var transaction = await dbContext.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable, cancellationToken);
                    await AudioLocationSqlLock.AcquireAsync(dbContext, "Exclusive", cancellationToken);
                    var receipt = await ReadReceiptAsync(dbContext, captured, cancellationToken);
                    if (receipt is not null)
                    {
                        return Committed(receipt.ToResult());
                    }

                    // This locking read settles any earlier attempt before we retry the approved writes.
                    commitNeedsConfirmation = false;
                    if (!await IsSourceCurrentAsync(captured, cancellationToken))
                    {
                        return Stale("The backup file has changed or is no longer readable.");
                    }

                    IncrementalImportPlan plan;
                    IncrementalAudioInventory inventory;
                    GenreDefinition[] addedGenres;
                    string signature;
                    try
                    {
                        (plan, inventory, addedGenres, signature) = await ReadPlanAsync(
                            dbContext, captured.Document, captured.SourceDigest, captured.ConfirmedLegacyMatches,
                            cancellationToken);
                    }
                    catch (InvalidDataException exception)
                    {
                        return Stale(exception.Message);
                    }

                    if (!string.Equals(signature, captured.Signature, StringComparison.Ordinal))
                    {
                        return Stale("The catalog or file inventory changed after you opened the preview.");
                    }

                    await ApplyPlanAsync(dbContext, plan, inventory, addedGenres, cancellationToken);
                    var result = Summarize(plan, addedGenres);
                    dbContext.IncrementalImportReceipts.Add(new IncrementalImportReceipt
                    {
                        OperationId = captured.OperationId,
                        PlanSignature = signature,
                        AddedDiscCount = result.AddedDiscCount,
                        UpdatedDiscCount = result.UpdatedDiscCount,
                        AddedTrackCount = result.AddedTrackCount,
                        UpdatedTrackCount = result.UpdatedTrackCount,
                        SkippedDiscCount = result.SkippedDiscCount,
                        SkippedTrackCount = result.SkippedTrackCount,
                        AddedGenreCount = result.AddedGenreCount
                    });
                    await dbContext.SaveChangesAsync(cancellationToken);
                    commitNeedsConfirmation = true;
                    await transaction.CommitAsync(cancellationToken);
                    return Committed(result);
                },
                cancellationToken);
        }
        catch (Exception) when (commitNeedsConfirmation)
        {
            IncrementalImportReceipt? receipt;
            try
            {
                // A lost acknowledgement can coincide with caller cancellation or a dead connection.
                using var verificationDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var verificationToken = verificationDeadline.Token;
                receipt = await DbContextRetryExecutor.ExecuteAsync(
                    dbContextFactory,
                    async dbContext =>
                    {
                        if (CatalogAddress.Read(dbContext) != captured.Catalog)
                        {
                            throw new InvalidOperationException("The destination catalog changed during import.");
                        }

                        await using var transaction = await dbContext.Database.BeginTransactionAsync(
                            IsolationLevel.Serializable, verificationToken);
                        return await ReadReceiptAsync(dbContext, captured, verificationToken);
                    },
                    verificationToken);
            }
            catch (Exception)
            {
                return new(CadenzaIncrementalImportStatus.Indeterminate, Message:
                    $"Cadenza could not verify whether import {captured.OperationId} committed.");
            }

            if (receipt is not null)
            {
                return Committed(receipt.ToResult());
            }

            throw;
        }
    }

    // Reconstructs the plan and combines metadata, inventory, and source evidence into an approval signature.
    private static async Task<(
        IncrementalImportPlan Plan, IncrementalAudioInventory Inventory, GenreDefinition[] AddedGenres, string Signature)> ReadPlanAsync(
        CadenzaDbContext dbContext,
        CadenzaBackupDocument document,
        string sourceDigest,
        IReadOnlySet<CadenzaLegacyImportMatch> confirmedMatches,
        CancellationToken cancellationToken)
    {
        var catalog = await IncrementalImportCatalogReader.ReadAsync(dbContext, document, cancellationToken);
        var plan = IncrementalCatalogImportPlanner.Create(document, catalog, confirmedMatches);
        CadenzaBackupValidator.ValidateIncrementalImportPlan(plan);
        var currentDefinitions = await dbContext.Genres.AsNoTracking().OrderBy(genre => genre.Key).ToArrayAsync(cancellationToken);
        var currentGenres = BackupGenreCatalog.ForExistingCatalog(currentDefinitions);
        var addedGenres = document.FormatVersion >= 8 ? BackupGenreCatalog.PlanIncrementalAdditions(plan, currentGenres) : [];
        var effectiveGenres = new GenreCatalogSnapshot(currentGenres.Definitions.Concat(addedGenres));
        var inventory = await BackupAudioLocationImporter.ReadIncrementalAsync(dbContext, plan, effectiveGenres, cancellationToken);
        IncrementalImportFieldDetails.Describe(plan, effectiveGenres);
        IncrementalImportEvidence.AddInventoryChanges(plan, inventory);
        var signature = await IncrementalImportEvidence.CreateSignatureAsync(
            dbContext, plan, inventory, sourceDigest, currentDefinitions, cancellationToken);
        return (plan, inventory, addedGenres, signature);
    }

    private static CadenzaBackupImportResult Summarize(IncrementalImportPlan plan, GenreDefinition[] addedGenres) =>
        plan.ToResult() with { AddedGenreCount = addedGenres.Length };

    // Stages approved catalog and audio inventory mutations for the surrounding transaction.
    private static async Task ApplyPlanAsync(
        CadenzaDbContext dbContext,
        IncrementalImportPlan plan,
        IncrementalAudioInventory inventory,
        GenreDefinition[] addedGenres,
        CancellationToken cancellationToken)
    {
        dbContext.PreserveSuppliedLastModified = true;
        dbContext.Genres.AddRange(addedGenres);
        if (addedGenres.Length > 0)
        {
            var settings = await dbContext.GenrePresentation.FindAsync([GenrePresentationSettings.SingletonId], cancellationToken);
            if (settings?.NavigationLayout is { } layout)
            {
                var definitions = await dbContext.Genres.AsNoTracking().ToArrayAsync(cancellationToken);
                settings.SetNavigation(GenreNavigationLayout.Fit(layout, definitions.Concat(addedGenres)));
            }
        }
        IncrementalCadenzaImportApplier.Apply(dbContext, plan);
        if (plan.AddedDiscs.Count > 0 || plan.UpdatedDiscs.Count > 0)
        {
            await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(
                dbContext, plan.NextDiscIndexAfterImportedDiscs(), cancellationToken);
        }

        await MusicIndexTrackPositionStore.SaveCatalogChangesAsync(dbContext, cancellationToken);
        await BackupAudioLocationImporter.ApplyIncrementalAsync(
            dbContext, inventory, plan.GetAffectedDiscIndexes(), cancellationToken);
        await BackupGenreCatalog.RetainUnboundSourcesAsync(dbContext, plan.Document,
            cancellationToken, addedGenres.Select(genre => genre.Key).ToHashSet());
    }

    // Reads durable confirmation for the exact approval so retry can recognize an earlier commit.
    private static async Task<IncrementalImportReceipt?> ReadReceiptAsync(
        CadenzaDbContext dbContext,
        Approval approval,
        CancellationToken cancellationToken)
    {
        var receipt = await dbContext.IncrementalImportReceipts.AsNoTracking()
            .SingleOrDefaultAsync(row => row.OperationId == approval.OperationId, cancellationToken);
        if (receipt is not null && !string.Equals(receipt.PlanSignature, approval.Signature, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The import receipt does not match the approved preview.");
        }

        return receipt;
    }

    private static CadenzaIncrementalImportOutcome Stale(string reason) =>
        new(CadenzaIncrementalImportStatus.StalePreview, Message: $"{reason} Open a new preview before applying changes.");

    private static CadenzaIncrementalImportOutcome Committed(CadenzaBackupImportResult result) =>
        new(CadenzaIncrementalImportStatus.Committed, result);

    private static async Task<bool> IsSourceCurrentAsync(Approval approval, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(approval.SourcePath);
            return string.Equals(await GetDigestAsync(stream, cancellationToken), approval.SourceDigest,
                StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static async Task<string> GetDigestAsync(Stream stream, CancellationToken cancellationToken) =>
        Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));

    private static CadenzaBackupDocument Freeze(CadenzaBackupDocument document) => document with
    {
        Discs = Array.AsReadOnly(document.Discs.Select(disc => disc with
        {
            // Legacy additions receive their IDs at preparation, so every write attempt uses the same IDs.
            PortableId = document.FormatVersion >= 7 ? disc.PortableId : Guid.NewGuid(),
            Tracks = Array.AsReadOnly((disc.Tracks ?? [])
                .Select(track => document.FormatVersion >= 7 ? track : track with { PortableId = Guid.NewGuid() })
                .ToArray())
        }).ToArray()),
        AudioStorageRoots = FreezeOptional(document.AudioStorageRoots),
        DiscFileLocations = FreezeOptional(document.DiscFileLocations),
        AudioFileLocations = FreezeOptional(document.AudioFileLocations),
        Genres = FreezeOptional(document.Genres)
    };

    private static IReadOnlyCollection<T>? FreezeOptional<T>(IReadOnlyCollection<T>? values) =>
        values is null ? null : Array.AsReadOnly(values.ToArray());

    // Binds the reviewed changes to the original source, catalog address, and verified signature.
    private sealed class Approval(
        Guid operationId,
        CadenzaBackupImportResult summary,
        IReadOnlyList<CadenzaIncrementalImportChange> changes,
        CatalogAddress catalog,
        string sourcePath,
        string sourceDigest,
        CadenzaBackupDocument document,
        IReadOnlySet<CadenzaLegacyImportMatch> confirmedLegacyMatches,
        string signature) : CadenzaIncrementalImportApproval(operationId, summary, changes)
    {
        public CatalogAddress Catalog { get; } = catalog;
        public string SourcePath { get; } = sourcePath;
        public string SourceDigest { get; } = sourceDigest;
        public CadenzaBackupDocument Document { get; } = document;
        public IReadOnlySet<CadenzaLegacyImportMatch> ConfirmedLegacyMatches { get; } = confirmedLegacyMatches;
        public string Signature { get; } = signature;
    }

    // Identifies the SQL destination an approval was prepared against.
    private sealed record CatalogAddress(string DataSource, string Database)
    {
        // Captures the effective server and database from the active catalog context.
        public static CatalogAddress Read(CadenzaDbContext dbContext)
        {
            var connection = dbContext.Database.GetDbConnection();
            return new CatalogAddress(connection.DataSource, connection.Database);
        }
    }
}
