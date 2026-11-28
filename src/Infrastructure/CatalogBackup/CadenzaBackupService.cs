using System.Data;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

// Implements consistent native export and checked catalog replacement, and delegates incremental imports.
public sealed class CadenzaBackupService : ICadenzaBackupService
{
    public const int CurrentFormatVersion = 8;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly IDbContextFactory<CadenzaDbContext> dbContextFactory;
    private readonly IMusicImportService? musicImportService;
    private readonly IncrementalCadenzaBackupImporter incrementalImporter;

    // Connects the SQL catalog contexts and optional CSV import source used by backup workflows.
    public CadenzaBackupService(
        IDbContextFactory<CadenzaDbContext> dbContextFactory,
        IMusicImportService? musicImportService = null)
    {
        this.dbContextFactory = dbContextFactory;
        this.musicImportService = musicImportService;
        incrementalImporter = new IncrementalCadenzaBackupImporter(dbContextFactory);
    }

    // Captures one committed SQL snapshot before publishing the serialized backup document.
    public async Task ExportAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A backup file path is required.", nameof(filePath));
        }

        var document = await BuildDocumentAsync(cancellationToken);
        await WriteDocumentAsync(filePath, document, cancellationToken);
    }

    private static async Task WriteDocumentAsync(
        string filePath,
        CadenzaBackupDocument document,
        CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = Path.Combine(
            directory ?? Directory.GetCurrentDirectory(),
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    // Runs the replacement workflow for a native backup source.
    public async Task<CadenzaReplacementResult> ReplaceFromBackupAsync(
        string filePath, CancellationToken cancellationToken = default)
    {
        var preview = await PrepareReplacementAsync(filePath, allowCsv: false, cancellationToken);
        return await ApplyReplacementAsync(preview, cancellationToken);
    }

    // Runs preparation and replacement for an allowed native or CSV import file.
    public async Task<CadenzaReplacementResult> ReplaceFromImportFileAsync(
        string filePath, CancellationToken cancellationToken = default)
    {
        var preview = await PrepareReplacementAsync(filePath, cancellationToken);
        return await ApplyReplacementAsync(preview, cancellationToken);
    }

    // Prepares replacement data and file evidence for a later confirmed apply.
    public async Task<CadenzaReplacementPreview> PrepareReplacementAsync(
        string filePath, CancellationToken cancellationToken = default) =>
        await PrepareReplacementAsync(filePath, allowCsv: true, cancellationToken);

    // Parses the source and captures the identities, inputs, and validation evidence needed before replacement.
    private async Task<PreparedReplacement> PrepareReplacementAsync(
        string filePath, bool allowCsv, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        filePath = Path.GetFullPath(filePath);
        await using var stream = File.OpenRead(filePath);
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
        stream.Position = 0;

        if (allowCsv && string.Equals(Path.GetExtension(filePath), ".csv", StringComparison.OrdinalIgnoreCase))
        {
            if (musicImportService is null)
            {
                throw new InvalidOperationException("CSV import is not available.");
            }

            var discs = await musicImportService.ImportAsync(filePath, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (discs.Count == 0)
            {
                throw new InvalidDataException("The selected CSV does not contain any catalog records.");
            }

            CadenzaBackupValidator.ValidateImportedDiscs(discs);
            return new PreparedReplacement(filePath, digest, discs, DiscIndexAllocator.GetNextDiscIndexAfter(discs),
                Locations: null, [], [], new HashSet<string>(StringComparer.OrdinalIgnoreCase), []);
        }

        var document = await ReadDocumentAsync(stream, cancellationToken);
        CadenzaBackupValidator.ValidateStructure(document, CurrentFormatVersion);
        IReadOnlySet<string>? relatedRootKeys = document.FormatVersion >= 8 ? null
            : (document.AudioStorageRoots ?? []).OfType<CadenzaBackupStorageRoot>()
            .Select(root => root.Key).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (currentCatalog, localRoots) = await DbContextRetryExecutor.ExecuteAsync(dbContextFactory, async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            await AudioLocationSqlLock.AcquireAsync(context, "Shared", cancellationToken);
            var saved = await GenrePresentationSettings.ReadCatalogAsync(context, cancellationToken);
            var roots = await ReadLocalRootsAsync(context, relatedRootKeys, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (saved, roots);
        }, cancellationToken);

        var genreIssues = new List<CatalogRepairIssue>();
        var incomingDefinitions = document.FormatVersion >= 8 ? BackupGenreCatalog.ReadDefinitions(document, genreIssues) : [];
        if (document.FormatVersion >= 8 && incomingDefinitions.Length == 0)
        {
            genreIssues.Add(new CatalogRepairIssue("The backup contains no usable genre definitions. Cadenza will retain the current definitions."));
        }

        var catalog = incomingDefinitions.Length > 0 ? currentCatalog.WithDefinitions(incomingDefinitions) : currentCatalog;
        var presentation = document.FormatVersion >= 8
            ? BackupGenrePresentation.Read(document.GenrePresentation, catalog, JsonOptions, genreIssues) : null;
        var changes = BackupGenreCatalog.DescribeReplacement(currentCatalog.Definitions, incomingDefinitions).ToList();
        if (presentation is not null && (presentation.TierLabels != currentCatalog.TierLabels
            || !SameLayout(presentation.NavigationLayout, currentCatalog.CustomLayout)))
        {
            changes.Add("Apply the tier names and navigation order from the backup.");
        }
        var eligibleRoots = BackupGenreCatalog.MatchLocalRoots(document, localRoots, catalog);
        var native = CadenzaNativeRestorePlanner.Prepare(document,
            eligibleRoots, cancellationToken, catalog);
        var nextDiscIndex = Math.Max(document.NextDiscIndex, DiscIndexAllocator.GetNextDiscIndexAfter(native.Discs));

        return new PreparedReplacement(filePath, digest, native.Discs, nextDiscIndex, native.Locations,
            native.Evidence, Array.AsReadOnly(genreIssues.Concat(native.Issues).ToArray()),
            relatedRootKeys, localRoots.Select(LocalRootIdentity.From).ToArray())
        {
            OriginalNativeDocument = document,
            CurrentGenreCatalog = currentCatalog,
            IncomingDefinitions = incomingDefinitions,
            Presentation = presentation ?? (incomingDefinitions.Length > 0 && currentCatalog.CustomLayout is not null
                ? BackupGenrePresentation.FromCatalog(catalog) : null),
            GenreChanges = changes.AsReadOnly()
        };
    }

    // Rechecks the prepared file and applies the replacement only if its evidence remains current.
    public async Task<CadenzaReplacementResult> ApplyReplacementAsync(
        CadenzaReplacementPreview preview, CancellationToken cancellationToken = default)
    {
        if (preview is not PreparedReplacement prepared)
        {
            throw new ArgumentException("Cadenza needs a prepared replacement.", nameof(preview));
        }

        await using var stream = OpenPreparedFile(prepared.FilePath);
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
        if (digest != prepared.FileDigest)
        {
            throw new CadenzaReplacementExpiredException("The selected file changed. Review the new replacement before applying it.");
        }

        await ReplaceWithDiscsAsync(prepared, cancellationToken);
        return new CadenzaReplacementResult(prepared.DiscCount, prepared.TrackCount, prepared.Issues);
    }

    private static FileStream OpenPreparedFile(string filePath)
    {
        try
        {
            return File.OpenRead(filePath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CadenzaReplacementExpiredException($"The selected file is no longer readable. {exception.Message}");
        }
    }

    // Builds the native incremental preview with a durable operation identity.
    public Task<CadenzaIncrementalImportApproval> PrepareIncrementalImportAsync(
        string filePath,
        Guid operationId,
        CancellationToken cancellationToken = default) =>
        incrementalImporter.PrepareAsync(filePath, operationId, cancellationToken);

    // Rebuilds the preview with explicitly accepted legacy identity resolutions.
    public Task<CadenzaIncrementalImportApproval?> ReviewLegacyImportMatchesAsync(
        CadenzaIncrementalImportApproval preview,
        IReadOnlyCollection<CadenzaLegacyImportMatch> matches,
        Guid operationId,
        CancellationToken cancellationToken = default) =>
        incrementalImporter.ReviewLegacyMatchesAsync(preview, matches, operationId, cancellationToken);

    // Applies the prepared incremental changes through their receipt-aware transaction.
    public Task<CadenzaIncrementalImportOutcome> ApplyIncrementalImportAsync(
        CadenzaIncrementalImportApproval approval,
        CancellationToken cancellationToken = default) =>
        incrementalImporter.ApplyAsync(approval, cancellationToken);

    // Replaces the domain rows and reconciles backup and retained evidence in a single durable operation.
    private async Task ReplaceWithDiscsAsync(
        PreparedReplacement prepared,
        CancellationToken cancellationToken)
    {
        await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                dbContext.PreserveSuppliedLastModified = prepared.Locations is not null;
                var attemptDiscs = prepared.Discs.Select(CatalogEntityCloner.CloneDisc).ToArray();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, cancellationToken);
                await AudioLocationSqlLock.AcquireAsync(dbContext, "Exclusive", cancellationToken);
                await VerifyLocalRootsAsync(dbContext, prepared, cancellationToken);

                if (prepared.IncomingDefinitions.Count > 0)
                {
                    await BackupGenreCatalog.ApplyReplacementAsync(dbContext, prepared.IncomingDefinitions, cancellationToken);
                }
                if (prepared.Presentation is { } preferences)
                {
                    var settings = await GenrePresentationSettings.GetOrCreateAsync(dbContext, cancellationToken);
                    settings.SetTierLabels(preferences.TierLabels);
                    settings.SetNavigation(preferences.NavigationLayout);
                }

                await dbContext.CatalogRestoreEvidence.ExecuteDeleteAsync(cancellationToken);
                await dbContext.UnmatchedAudioLocations.ExecuteDeleteAsync(cancellationToken);
                await BackupAudioLocationImporter.PrepareForReplacementAsync(
                    dbContext,
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);

                dbContext.Tracks.RemoveRange(dbContext.Tracks);
                dbContext.Discs.RemoveRange(dbContext.Discs);
                await dbContext.SaveChangesAsync(cancellationToken);

                if (attemptDiscs.Length > 0)
                {
                    await dbContext.Discs.AddRangeAsync(attemptDiscs, cancellationToken);
                }

                await DiscIndexAllocator.ResetNextDiscIndexAsync(
                    dbContext,
                    prepared.NextDiscIndex,
                    cancellationToken);
                await MusicIndexTrackPositionStore.SaveCatalogChangesAsync(dbContext, cancellationToken);
                await BackupAudioLocationImporter.ApplyReplacementAsync(
                    dbContext,
                    prepared.Locations,
                    cancellationToken);
                if (prepared.OriginalNativeDocument is { } document)
                {
                    await BackupGenreCatalog.RetainUnboundSourcesAsync(dbContext, document, cancellationToken);
                }
                dbContext.CatalogRestoreEvidence.AddRange(prepared.Evidence.Select(item => item.Copy()));
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken);
    }

    // Rechecks affected root bindings after approval to prevent applying location evidence to a different path.
    private static async Task VerifyLocalRootsAsync(
        CadenzaDbContext dbContext, PreparedReplacement prepared, CancellationToken cancellationToken)
    {
        if (prepared.CurrentGenreCatalog is { } expected)
        {
            var saved = await GenrePresentationSettings.ReadCatalogAsync(dbContext, cancellationToken);
            if (!expected.HasSameDefinitions(saved))
            {
                throw new CadenzaReplacementExpiredException(
                    "The genre definitions changed. Review the replacement again with the current genres.");
            }
            if (expected.TierLabels != saved.TierLabels || !SameLayout(expected.CustomLayout, saved.CustomLayout))
            {
                throw new CadenzaReplacementExpiredException(
                    "The tier names or navigation order changed. Review the replacement again.");
            }
        }

        var current = await ReadLocalRootsAsync(dbContext, prepared.RelatedRootKeys, cancellationToken);
        if (!prepared.LocalRoots.ToHashSet().SetEquals(current.Select(LocalRootIdentity.From)))
        {
            throw new CadenzaReplacementExpiredException(
                "The SQL audio storage bindings changed. Review the replacement again with the current folders.");
        }
    }

    private static bool SameLayout(IReadOnlyList<GenreNavigationEntry>? first, IReadOnlyList<GenreNavigationEntry>? second) =>
        first is null ? second is null : second is not null && first.SequenceEqual(second);

    private static async Task<GenreSourceRows.Row[]> ReadLocalRootsAsync(
        CadenzaDbContext dbContext, IReadOnlySet<string>? relatedRootKeys, CancellationToken cancellationToken)
    {
        if (relatedRootKeys is { Count: 0 })
        {
            return [];
        }

        var roots = await GenreSourceRows.Query(dbContext).ToArrayAsync(cancellationToken);
        return relatedRootKeys is null ? roots : roots.Where(row => relatedRootKeys.Contains(row.Root.Key)).ToArray();
    }

    // Captures the local binding identity and enabled state used to validate a prepared restore.
    private sealed record LocalRootIdentity(
        int Id, string Key, string RootPath, bool Enabled, AudioStorageRootRole Role, TrackGenre? Genre, string? LegacyFolder)
    {
        public static LocalRootIdentity From(GenreSourceRows.Row row)
        {
            var root = row.ToModel();
            return new(row.Root.Id, root.Key, root.RootPath, row.Root.IsEnabled, root.Role, root.GenreKey, root.LegacyFolderName);
        }
    }

    // Keeps the validated replacement payload with the source digest and local bindings it was prepared against.
    private sealed record PreparedReplacement(
        string FilePath,
        string FileDigest,
        IReadOnlyCollection<Disc> Discs,
        int NextDiscIndex,
        CadenzaBackupDocument? Locations,
        IReadOnlyCollection<CatalogRestoreEvidence> Evidence,
        IReadOnlyCollection<CatalogRepairIssue> PreparedIssues,
        IReadOnlySet<string>? RelatedRootKeys,
        IReadOnlyCollection<LocalRootIdentity> LocalRoots)
        : CadenzaReplacementPreview(Discs.Count, Discs.Sum(disc => disc.Tracks.Count), PreparedIssues)
    {
        public CadenzaBackupDocument? OriginalNativeDocument { get; init; }
        public GenreCatalogSnapshot? CurrentGenreCatalog { get; init; }
        public IReadOnlyCollection<GenreDefinition> IncomingDefinitions { get; init; } = [];
        public BackupGenrePresentation? Presentation { get; init; }
    }

    private async Task<CadenzaBackupDocument> BuildDocumentAsync(CancellationToken cancellationToken)
    {
        return await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => BuildDocumentAttemptAsync(dbContext, cancellationToken),
            cancellationToken);
    }

    // Reads backup tables under one transaction so the export can reconstruct a coherent catalog.
    private static async Task<CadenzaBackupDocument> BuildDocumentAttemptAsync(
        CadenzaDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        await AudioLocationSqlLock.AcquireAsync(dbContext, "Shared", cancellationToken);

        var discs = await dbContext.Discs
            .AsNoTracking()
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .ToArrayAsync(cancellationToken);

        var discIds = discs.Select(disc => disc.Id).ToArray();
        var tracksByDiscId = (await dbContext.Tracks
                .AsNoTracking()
                .Where(track => discIds.Contains(track.DiscId))
                .OrderBy(track => track.DiscId)
                .ThenBy(track => track.TrackIndex)
                .ThenBy(track => track.Id)
                .ToArrayAsync(cancellationToken))
            .GroupBy(track => track.DiscId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        var nextDiscIndex = await GetNextDiscIndexAsync(dbContext, discs, cancellationToken);
        var roots = await GenreSourceRows.Query(dbContext).ToArrayAsync(cancellationToken);
        var catalog = await GenrePresentationSettings.ReadCatalogAsync(dbContext, cancellationToken);
        var discLocations = await dbContext.DiscFolderLocations
            .AsNoTracking()
            .Include(location => location.AudioStorageRoot)
            .Include(location => location.Disc)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);
        var audioFileLocations = await dbContext.AudioFileLocations
            .AsNoTracking()
            .Include(location => location.DiscFolderLocation)
            .ThenInclude(location => location.AudioStorageRoot)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);
        var repairEvidence = await dbContext.CatalogRestoreEvidence.AsNoTracking()
            .OrderBy(row => row.Id).ToArrayAsync(cancellationToken);

        var document = new CadenzaBackupDocument(
            CurrentFormatVersion,
            DateTime.UtcNow,
            "Cadenza",
            GetApplicationVersion(),
            nextDiscIndex,
            discs.Select(disc => CadenzaBackupMapper.ToBackupDisc(disc, tracksByDiscId)).ToArray(),
            roots.Select(row => new CadenzaBackupStorageRoot(
                    row.Root.Key,
                    row.Root.DisplayName,
                    row.Root.RootPath,
                    row.Root.Role.ToString(),
                    row.Root.PreferencePriority,
                    row.Root.IsEnabled,
                    row.ToModel().GenreKey?.Key))
                .ToArray(),
            discLocations.Select(location => new CadenzaBackupDiscLocation(
                    location.Disc?.DiscIndex,
                    location.ObservedDiscIndex,
                    location.AudioStorageRoot.Key,
                    location.RelativeFolderPath,
                    location.SegmentSuffix,
                    location.NamingFormat.ToString(),
                    location.Status.ToString(),
                    location.LastSeenUtc,
                    location.LastVerifiedUtc))
                .ToArray(),
            audioFileLocations.Select(location => new CadenzaBackupAudioFileLocation(
                    location.PhysicalTrackIndex,
                    location.DiscFolderLocation.AudioStorageRoot.Key,
                    location.DiscFolderLocation.RelativeFolderPath,
                    location.RelativeFilePath,
                    location.Status.ToString(),
                    location.LastSeenUtc,
                    location.LastVerifiedUtc))
                .ToArray(),
            Genres: catalog.Definitions.OrderBy(genre => genre.Key.Key, StringComparer.OrdinalIgnoreCase)
                .Select(BackupGenreCatalog.ToBackup).ToArray(),
            GenrePresentation: JsonSerializer.SerializeToElement(BackupGenrePresentation.FromCatalog(catalog), JsonOptions));

        await transaction.CommitAsync(cancellationToken);
        return CadenzaRestoreEvidenceProjection.RestoreOriginalValues(document, repairEvidence);
    }

    private static async Task<int> GetNextDiscIndexAsync(
        CadenzaDbContext dbContext,
        IReadOnlyCollection<Disc> discs,
        CancellationToken cancellationToken)
    {
        var catalogState = await dbContext.CatalogStates
            .AsNoTracking()
            .SingleOrDefaultAsync(state => state.Id == 1, cancellationToken);

        return catalogState?.NextDiscIndex ?? DiscIndexAllocator.GetNextDiscIndexAfter(discs);
    }

    private static string? GetApplicationVersion()
    {
        return Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
    }

    internal static async Task<CadenzaBackupDocument> ReadAndValidateDocumentAsync(
        Stream stream,
        bool validateReplacementRows,
        CancellationToken cancellationToken)
    {
        var document = await ReadDocumentAsync(stream, cancellationToken);
        CadenzaBackupValidator.ValidateDocument(
            document,
            CurrentFormatVersion,
            validateReplacementRows);
        return document;
    }

    private static async Task<CadenzaBackupDocument> ReadDocumentAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<CadenzaBackupDocument>(stream, JsonOptions, cancellationToken)
                ?? throw new InvalidDataException("The backup file is empty or invalid.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Cadenza could not read the selected backup or its required catalog fields.", exception);
        }
    }

}
