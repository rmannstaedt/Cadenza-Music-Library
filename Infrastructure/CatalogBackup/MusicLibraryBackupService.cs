using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Infrastructure.Backup;

public sealed class MusicLibraryBackupService : IMusicLibraryBackupService
{
    public const int CurrentFormatVersion = 3;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;
    private readonly IMusicImportService? musicImportService;

    public MusicLibraryBackupService(
        IDbContextFactory<MusicLibraryDbContext> dbContextFactory,
        IMusicImportService? musicImportService = null)
    {
        this.dbContextFactory = dbContextFactory;
        this.musicImportService = musicImportService;
    }

    public async Task ExportAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A backup file path is required.", nameof(filePath));
        }

        var document = await BuildDocumentAsync(cancellationToken);
        var directory = Path.GetDirectoryName(filePath);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(filePath);
        await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken);
    }

    public async Task ReplaceFromBackupAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var document = await ReadAndValidateDocumentAsync(filePath, validateReplacementRows: true, cancellationToken);
        var discs = MapImportedDiscs(document);
        var nextDiscIndex = Math.Max(
            document.NextDiscIndex,
            DiscIndexAllocator.GetNextDiscIndexAfter(discs));

        await ReplaceWithDiscsAsync(
            discs,
            nextDiscIndex,
            preserveSuppliedLastModified: true,
            cancellationToken);
    }

    public async Task ReplaceFromImportFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(filePath);

        if (string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            if (musicImportService is null)
            {
                throw new InvalidOperationException("CSV import is not available.");
            }

            var discs = await musicImportService.ImportAsync(filePath, cancellationToken);
            ValidateImportedDiscs(discs);
            await ReplaceWithDiscsAsync(
                discs,
                DiscIndexAllocator.GetNextDiscIndexAfter(discs),
                preserveSuppliedLastModified: false,
                cancellationToken);
            return;
        }

        await ReplaceFromBackupAsync(filePath, cancellationToken);
    }

    public async Task<MusicLibraryBackupImportResult> ImportNewOrModifiedFromBackupAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        var document = await ReadAndValidateDocumentAsync(filePath, validateReplacementRows: false, cancellationToken);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.PreserveSuppliedLastModified = true;
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        MusicLibraryBackupImportResult result = new(0, 0, 0, 0, 0, 0);

        await executionStrategy.ExecuteAsync(async () =>
        {
            var plan = await BuildIncrementalImportPlanAsync(dbContext, document, cancellationToken);
            ValidateIncrementalImportPlan(plan);

            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            ApplyIncrementalImportPlan(dbContext, plan);

            if (plan.AddedDiscs.Count > 0 || plan.UpdatedDiscs.Count > 0)
            {
                await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(
                    dbContext,
                    plan.NextDiscIndexAfterImportedDiscs(),
                    cancellationToken);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            result = plan.ToResult();
        });

        return result;
    }

    public async Task<MusicLibraryBackupImportResult> PreviewNewOrModifiedFromBackupAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        var document = await ReadAndValidateDocumentAsync(filePath, validateReplacementRows: false, cancellationToken);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var plan = await BuildIncrementalImportPlanAsync(dbContext, document, cancellationToken);
        ValidateIncrementalImportPlan(plan);
        return plan.ToResult();
    }

    private async Task ReplaceWithDiscsAsync(
        IReadOnlyCollection<Disc> discs,
        int nextDiscIndex,
        bool preserveSuppliedLastModified,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.PreserveSuppliedLastModified = preserveSuppliedLastModified;
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            dbContext.Tracks.RemoveRange(dbContext.Tracks);
            dbContext.Discs.RemoveRange(dbContext.Discs);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (discs.Count > 0)
            {
                await dbContext.Discs.AddRangeAsync(discs, cancellationToken);
            }

            await DiscIndexAllocator.ResetNextDiscIndexAsync(
                dbContext,
                nextDiscIndex,
                cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    private async Task<MusicLibraryBackupDocument> BuildDocumentAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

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

        return new MusicLibraryBackupDocument(
            CurrentFormatVersion,
            DateTime.UtcNow,
            "Music Library",
            GetApplicationVersion(),
            nextDiscIndex,
            discs.Select(disc => MapDisc(disc, tracksByDiscId)).ToArray());
    }

    private static MusicLibraryBackupDisc MapDisc(
        Disc disc,
        IReadOnlyDictionary<int, Track[]> tracksByDiscId)
    {
        tracksByDiscId.TryGetValue(disc.Id, out var tracks);

        return new MusicLibraryBackupDisc(
            disc.DiscIndex,
            disc.Title,
            disc.Label,
            disc.Quality.ToString(),
            disc.NotesMarkdown,
            NormalizeUtc(disc.LastModified),
            (tracks ?? [])
                .Select(MapTrack)
                .ToArray());
    }

    private static MusicLibraryBackupTrack MapTrack(Track track)
    {
        return new MusicLibraryBackupTrack(
            track.TrackIndex,
            track.Genre.ToString(),
            track.Composer,
            track.Opus,
            track.Title,
            track.Conductor,
            track.Orchestra,
            track.FiledUnder,
            track.PerformedBy,
            track.NotesMarkdown,
            NormalizeUtc(track.LastModified));
    }

    private static async Task<int> GetNextDiscIndexAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyCollection<Disc> discs,
        CancellationToken cancellationToken)
    {
        var catalogState = await dbContext.CatalogStates
            .AsNoTracking()
            .SingleOrDefaultAsync(state => state.Id == 1, cancellationToken);

        return catalogState?.NextDiscIndex ?? DiscIndexAllocator.GetNextDiscIndexAfter(discs);
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        if (value == default)
        {
            return default;
        }

        return value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    private static string? GetApplicationVersion()
    {
        return Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
    }

    private static async Task<MusicLibraryBackupDocument> ReadAndValidateDocumentAsync(
        string filePath,
        bool validateReplacementRows,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A backup file path is required.", nameof(filePath));
        }

        await using var stream = File.OpenRead(filePath);
        var document = await JsonSerializer.DeserializeAsync<MusicLibraryBackupDocument>(
            stream,
            JsonOptions,
            cancellationToken);

        if (document is null)
        {
            throw new InvalidDataException("The backup file is empty or invalid.");
        }

        ValidateDocument(document, validateReplacementRows);
        return document;
    }

    private static void ValidateDocument(
        MusicLibraryBackupDocument document,
        bool validateReplacementRows)
    {
        if (document.FormatVersion != CurrentFormatVersion)
        {
            throw new InvalidDataException(
                $"Unsupported Music Library backup format version {document.FormatVersion}.");
        }

        if (document.NextDiscIndex < 1)
        {
            throw new InvalidDataException("The backup has an invalid next disc index.");
        }

        if (document.Discs is null)
        {
            throw new InvalidDataException("The backup does not contain a disc collection.");
        }

        if (validateReplacementRows)
        {
            ValidateReplacementRows(document.Discs, allowLegacySoundsOtherBackupRows: true);
        }
    }

    private static void ValidateReplacementRows(
        IReadOnlyCollection<MusicLibraryBackupDisc> discs,
        bool allowLegacySoundsOtherBackupRows)
    {
        var discIndexes = new HashSet<int>();

        foreach (var disc in discs)
        {
            ValidateDisc(
                disc,
                discIndexes,
                requireTrackIndex: false,
                allowLegacySoundsOtherBackupRows: allowLegacySoundsOtherBackupRows);
        }
    }

    private static void ValidateImportedDiscs(IReadOnlyCollection<Disc> discs)
    {
        var validationRows = discs
            .Select(disc => new MusicLibraryBackupDisc(
                disc.DiscIndex,
                disc.Title,
                disc.Label,
                disc.Quality.ToString(),
                disc.NotesMarkdown,
                null,
                disc.Tracks
                    .Select(track => new MusicLibraryBackupTrack(
                        track.TrackIndex,
                        track.Genre.ToString(),
                        track.Composer,
                        track.Opus,
                        track.Title,
                        track.Conductor,
                        track.Orchestra,
                        track.FiledUnder,
                        track.PerformedBy,
                        track.NotesMarkdown,
                        null))
                    .ToArray()))
            .ToArray();

        ValidateReplacementRows(validationRows, allowLegacySoundsOtherBackupRows: false);
    }

    private static void ValidateDisc(
        MusicLibraryBackupDisc disc,
        HashSet<int> discIndexes,
        bool requireTrackIndex,
        bool allowLegacySoundsOtherBackupRows)
    {
        if (disc.DiscIndex < 1)
        {
            throw new InvalidDataException("The backup contains a disc with an invalid disc index.");
        }

        if (!discIndexes.Add(disc.DiscIndex))
        {
            throw new InvalidDataException($"The backup contains duplicate disc index {disc.DiscIndex}.");
        }

        ValidateDiscMetadata(disc);

        if (disc.Tracks is null || disc.Tracks.Count == 0)
        {
            throw new InvalidDataException($"The backup contains disc {disc.DiscIndex} without tracks.");
        }

        var trackIndexes = new HashSet<int>();
        foreach (var track in disc.Tracks)
        {
            ValidateTrack(
                track,
                disc.DiscIndex,
                trackIndexes,
                requireTrackIndex,
                allowLegacySoundsOtherBackupRows);
        }
    }

    private static void ValidateDiscMetadata(MusicLibraryBackupDisc disc)
    {
        ValidateRequiredString(disc.Title, "disc title", 256);
        ValidatePresentString(disc.Label, "disc label", 256);
        ValidateEnum<DiscQuality>(disc.Quality, "disc quality");

        if (disc.NotesMarkdown is null)
        {
            throw new InvalidDataException("The backup contains a disc with missing notes.");
        }
    }

    private static void ValidateTrack(
        MusicLibraryBackupTrack track,
        int discIndex,
        HashSet<int> trackIndexes,
        bool requireTrackIndex,
        bool allowLegacySoundsOtherBackupRows)
    {
        if (requireTrackIndex && track.TrackIndex < 1)
        {
            throw new InvalidDataException(
                $"The backup contains a track on disc {discIndex} without a valid track index.");
        }

        if (track.TrackIndex > 0 && !trackIndexes.Add(track.TrackIndex))
        {
            throw new InvalidDataException(
                $"The backup contains duplicate track index {track.TrackIndex} on disc {discIndex}.");
        }

        ValidateTrackFields(track, discIndex, allowLegacySoundsOtherBackupRows);
    }

    private static void ValidateTrackFields(
        MusicLibraryBackupTrack track,
        int discIndex,
        bool allowLegacySoundsOtherBackupRows)
    {
        var genre = ValidateEnum<TrackGenre>(track.Genre, $"genre for disc {discIndex}");

        if (genre == TrackGenre.Unknown)
        {
            throw new InvalidDataException($"The backup contains an empty genre for disc {discIndex}.");
        }

        ValidatePresentString(track.Composer, $"composer for disc {discIndex}", 256);
        ValidateStringLength(track.Opus, $"opus for disc {discIndex}", 128);
        ValidateRequiredString(track.Title, $"track title for disc {discIndex}", 256);
        ValidateStringLength(track.Conductor, $"conductor for disc {discIndex}", 256);
        ValidateStringLength(track.Orchestra, $"orchestra for disc {discIndex}", 256);
        ValidateStringLength(track.FiledUnder, $"filed under for disc {discIndex}", 256);
        ValidateStringLength(track.PerformedBy, $"performed by for disc {discIndex}", 1024);

        if (!CanOmitComposerOrPerformer(genre, track, allowLegacySoundsOtherBackupRows)
            && string.IsNullOrWhiteSpace(track.Composer)
            && string.IsNullOrWhiteSpace(track.PerformedBy))
        {
            throw new InvalidDataException(
                $"The backup contains a track on disc {discIndex} without composer or performed by.");
        }

        if (track.NotesMarkdown is null)
        {
            throw new InvalidDataException($"The backup contains a track on disc {discIndex} with missing notes.");
        }
    }

    private static IReadOnlyCollection<Disc> MapImportedDiscs(MusicLibraryBackupDocument document)
    {
        return document.Discs
            .Select(MapImportedDisc)
            .ToArray();
    }

    private static Disc MapImportedDisc(MusicLibraryBackupDisc source)
    {
        var disc = new Disc
        {
            DiscIndex = source.DiscIndex,
            Title = source.Title.Trim(),
            Label = source.Label.Trim(),
            Quality = ParseEnum<DiscQuality>(source.Quality),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = source.LastModifiedUtc.HasValue
                ? NormalizeUtc(source.LastModifiedUtc.Value)
                : default
        };

        foreach (var track in source.Tracks.Select(MapImportedTrack))
        {
            disc.Tracks.Add(track);
        }

        AssignMissingTrackIndexes(disc);
        return disc;
    }

    private static Track MapImportedTrack(MusicLibraryBackupTrack source)
    {
        return new Track
        {
            TrackIndex = source.TrackIndex,
            Genre = ParseTrackGenre(source),
            Composer = source.Composer.Trim(),
            Opus = NormalizeOptional(source.Opus),
            Title = source.Title.Trim(),
            Conductor = NormalizeOptional(source.Conductor),
            Orchestra = NormalizeOptional(source.Orchestra),
            FiledUnder = NormalizeOptional(source.FiledUnder),
            PerformedBy = NormalizeOptional(source.PerformedBy),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = source.LastModifiedUtc.HasValue
                ? NormalizeUtc(source.LastModifiedUtc.Value)
                : default
        };
    }

    private static async Task<IncrementalImportPlan> BuildIncrementalImportPlanAsync(
        MusicLibraryDbContext dbContext,
        MusicLibraryBackupDocument document,
        CancellationToken cancellationToken)
    {
        var existingDiscs = await dbContext.Discs
            .Include(disc => disc.Tracks)
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var existingTracks = existingDiscs.Values
            .SelectMany(disc => disc.Tracks)
            .ToDictionary(track => new TrackKey(track.Disc.DiscIndex, track.TrackIndex));
        var plan = new IncrementalImportPlan(document, existingDiscs);
        var seenDiscIndexes = new HashSet<int>();
        var seenTrackKeys = new HashSet<TrackKey>();

        foreach (var sourceDisc in document.Discs)
        {
            var eligibleDisc = TryGetEligibleRow(
                sourceDisc.LastModifiedUtc,
                isDisc: true,
                plan,
                out var sourceDiscLastModified);

            if (eligibleDisc && !seenDiscIndexes.Add(sourceDisc.DiscIndex))
            {
                throw new InvalidDataException($"The backup contains duplicate import disc index {sourceDisc.DiscIndex}.");
            }

            existingDiscs.TryGetValue(sourceDisc.DiscIndex, out var existingDisc);
            var discIsNew = eligibleDisc && existingDisc is null;
            var discIsUpdated = eligibleDisc
                && existingDisc is not null
                && sourceDiscLastModified > NormalizeUtc(existingDisc.LastModified);

            if (discIsNew)
            {
                plan.AddedDiscs.Add(new IncrementalDiscImport(sourceDisc, sourceDiscLastModified));
            }
            else if (discIsUpdated)
            {
                plan.UpdatedDiscs.Add(new IncrementalDiscUpdate(sourceDisc, existingDisc!, sourceDiscLastModified));
            }

            foreach (var sourceTrack in sourceDisc.Tracks ?? [])
            {
                var eligibleTrack = TryGetEligibleRow(
                    sourceTrack.LastModifiedUtc,
                    isDisc: false,
                    plan,
                    out var sourceTrackLastModified);

                if (!eligibleTrack)
                {
                    continue;
                }

                if (sourceTrack.TrackIndex < 1)
                {
                    throw new InvalidDataException(
                        $"The backup contains an importable track on disc {sourceDisc.DiscIndex} without a valid track index.");
                }

                var trackKey = new TrackKey(sourceDisc.DiscIndex, sourceTrack.TrackIndex);
                if (!seenTrackKeys.Add(trackKey))
                {
                    throw new InvalidDataException(
                        $"The backup contains duplicate track index {sourceTrack.TrackIndex} on disc {sourceDisc.DiscIndex}.");
                }

                if (!eligibleDisc && existingDisc is null)
                {
                    throw new InvalidDataException(
                        $"The backup contains an importable track on disc {sourceDisc.DiscIndex}, but the parent disc cannot be identified or imported.");
                }

                existingTracks.TryGetValue(trackKey, out var existingTrack);

                if (existingTrack is null)
                {
                    plan.AddedTracks.Add(new IncrementalTrackImport(
                        sourceDisc,
                        sourceTrack,
                        sourceTrackLastModified));
                }
                else if (sourceTrackLastModified > NormalizeUtc(existingTrack.LastModified))
                {
                    plan.UpdatedTracks.Add(new IncrementalTrackUpdate(
                        sourceDisc,
                        sourceTrack,
                        existingTrack,
                        sourceTrackLastModified));
                }
                else
                {
                    plan.SkippedTrackCount++;
                }
            }

            if (eligibleDisc && !discIsNew && !discIsUpdated)
            {
                plan.SkippedDiscCount++;
            }
        }

        foreach (var addedDisc in plan.AddedDiscs.ToArray())
        {
            var addedTrackCount = plan.AddedTracks.Count(track => track.SourceDisc.DiscIndex == addedDisc.Source.DiscIndex);

            if (addedTrackCount == 0)
            {
                throw new InvalidDataException(
                    $"The backup contains new disc {addedDisc.Source.DiscIndex}, but no importable tracks for that disc.");
            }
        }

        return plan;
    }

    private static bool TryGetEligibleRow(
        DateTime? lastModified,
        bool isDisc,
        IncrementalImportPlan plan,
        out DateTime rowLastModified)
    {
        rowLastModified = default;

        if (!lastModified.HasValue || lastModified.Value == default)
        {
            if (isDisc)
            {
                plan.SkippedDiscCount++;
            }
            else
            {
                plan.SkippedTrackCount++;
            }

            return false;
        }

        rowLastModified = NormalizeUtc(lastModified.Value);
        return true;
    }

    private static void ValidateIncrementalImportPlan(IncrementalImportPlan plan)
    {
        var discIndexes = new HashSet<int>();

        foreach (var disc in plan.AddedDiscs.Select(item => item.Source)
                     .Concat(plan.UpdatedDiscs.Select(item => item.Source)))
        {
            if (!discIndexes.Add(disc.DiscIndex))
            {
                throw new InvalidDataException($"The backup contains duplicate import disc index {disc.DiscIndex}.");
            }

            ValidateDiscMetadata(disc);
        }

        var trackIndexesByDisc = new Dictionary<int, HashSet<int>>();
        foreach (var track in plan.AddedTracks.Concat(plan.UpdatedTracks.Select(update => update.ToImport())))
        {
            var trackIndexes = GetTrackIndexSet(trackIndexesByDisc, track.SourceDisc.DiscIndex);
            ValidateTrack(
                track.SourceTrack,
                track.SourceDisc.DiscIndex,
                trackIndexes,
                requireTrackIndex: true,
                allowLegacySoundsOtherBackupRows: true);
        }
    }

    private static HashSet<int> GetTrackIndexSet(
        Dictionary<int, HashSet<int>> trackIndexesByDisc,
        int discIndex)
    {
        if (!trackIndexesByDisc.TryGetValue(discIndex, out var trackIndexes))
        {
            trackIndexes = [];
            trackIndexesByDisc.Add(discIndex, trackIndexes);
        }

        return trackIndexes;
    }

    private static void ApplyIncrementalImportPlan(
        MusicLibraryDbContext dbContext,
        IncrementalImportPlan plan)
    {
        var addedDiscsByDiscIndex = new Dictionary<int, Disc>();

        foreach (var addedDisc in plan.AddedDiscs)
        {
            var disc = MapImportedDiscWithoutTracks(addedDisc.Source, addedDisc.LastModifiedUtc);
            dbContext.Discs.Add(disc);
            addedDiscsByDiscIndex[addedDisc.Source.DiscIndex] = disc;
        }

        foreach (var updatedDisc in plan.UpdatedDiscs)
        {
            ApplyDiscFields(updatedDisc.ExistingDisc, updatedDisc.Source, updatedDisc.LastModifiedUtc);
        }

        foreach (var addedTrack in plan.AddedTracks)
        {
            var track = MapImportedTrack(addedTrack.SourceTrack, addedTrack.LastModifiedUtc);

            if (addedDiscsByDiscIndex.TryGetValue(addedTrack.SourceDisc.DiscIndex, out var newDisc))
            {
                newDisc.Tracks.Add(track);
            }
            else
            {
                var existingDisc = plan.FindExistingDisc(addedTrack.SourceDisc.DiscIndex);

                if (existingDisc is null)
                {
                    throw new InvalidDataException(
                        $"The backup contains a new track on disc {addedTrack.SourceDisc.DiscIndex}, but the parent disc was not found.");
                }

                track.DiscId = existingDisc.Id;
                dbContext.Tracks.Add(track);
            }
        }

        foreach (var updatedTrack in plan.UpdatedTracks)
        {
            ApplyTrackFields(updatedTrack.ExistingTrack, updatedTrack.SourceTrack, updatedTrack.LastModifiedUtc);
        }
    }

    private static Disc MapImportedDiscWithoutTracks(
        MusicLibraryBackupDisc source,
        DateTime lastModifiedUtc)
    {
        return new Disc
        {
            DiscIndex = source.DiscIndex,
            Title = source.Title.Trim(),
            Label = source.Label.Trim(),
            Quality = ParseEnum<DiscQuality>(source.Quality),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = lastModifiedUtc
        };
    }

    private static Track MapImportedTrack(
        MusicLibraryBackupTrack source,
        DateTime lastModifiedUtc)
    {
        return new Track
        {
            TrackIndex = source.TrackIndex,
            Genre = ParseTrackGenre(source),
            Composer = source.Composer.Trim(),
            Opus = NormalizeOptional(source.Opus),
            Title = source.Title.Trim(),
            Conductor = NormalizeOptional(source.Conductor),
            Orchestra = NormalizeOptional(source.Orchestra),
            FiledUnder = NormalizeOptional(source.FiledUnder),
            PerformedBy = NormalizeOptional(source.PerformedBy),
            NotesMarkdown = source.NotesMarkdown,
            LastModified = lastModifiedUtc
        };
    }

    private static void ApplyDiscFields(
        Disc target,
        MusicLibraryBackupDisc source,
        DateTime lastModifiedUtc)
    {
        target.DiscIndex = source.DiscIndex;
        target.Title = source.Title.Trim();
        target.Label = source.Label.Trim();
        target.Quality = ParseEnum<DiscQuality>(source.Quality);
        target.NotesMarkdown = source.NotesMarkdown;
        target.LastModified = lastModifiedUtc;
    }

    private static void ApplyTrackFields(
        Track target,
        MusicLibraryBackupTrack source,
        DateTime lastModifiedUtc)
    {
        target.TrackIndex = source.TrackIndex;
        target.Genre = ParseTrackGenre(source);
        target.Composer = source.Composer.Trim();
        target.Opus = NormalizeOptional(source.Opus);
        target.Title = source.Title.Trim();
        target.Conductor = NormalizeOptional(source.Conductor);
        target.Orchestra = NormalizeOptional(source.Orchestra);
        target.FiledUnder = NormalizeOptional(source.FiledUnder);
        target.PerformedBy = NormalizeOptional(source.PerformedBy);
        target.NotesMarkdown = source.NotesMarkdown;
        target.LastModified = lastModifiedUtc;
    }

    private static void ValidateRequiredString(string? value, string fieldName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException($"The backup contains an empty {fieldName}.");
        }

        ValidateStringLength(value, fieldName, maxLength);
    }

    private static void ValidateStringLength(string? value, string fieldName, int maxLength)
    {
        if (value?.Length > maxLength)
        {
            throw new InvalidDataException(
                $"The backup contains a {fieldName} longer than {maxLength} characters.");
        }
    }

    private static void ValidatePresentString(string? value, string fieldName, int maxLength)
    {
        if (value is null)
        {
            throw new InvalidDataException($"The backup contains a missing {fieldName}.");
        }

        ValidateStringLength(value, fieldName, maxLength);
    }

    private static TEnum ValidateEnum<TEnum>(string? value, string fieldName)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsedValue)
            || !Enum.IsDefined(parsedValue))
        {
            throw new InvalidDataException($"The backup contains an invalid {fieldName} value.");
        }

        return parsedValue;
    }

    private static TEnum ParseEnum<TEnum>(string value)
        where TEnum : struct, Enum
    {
        return Enum.Parse<TEnum>(value, ignoreCase: true);
    }

    private static TrackGenre ParseTrackGenre(MusicLibraryBackupTrack source)
    {
        var genre = ParseEnum<TrackGenre>(source.Genre);
        return IsLegacySoundsOtherBackupRow(genre, source)
            ? TrackGenre.SoundsOther
            : genre;
    }

    private static bool CanOmitComposerOrPerformer(
        TrackGenre genre,
        MusicLibraryBackupTrack track,
        bool allowLegacySoundsOtherBackupRows)
    {
        return genre == TrackGenre.SoundsOther
            || (allowLegacySoundsOtherBackupRows && IsLegacySoundsOtherBackupRow(genre, track));
    }

    private static bool IsLegacySoundsOtherBackupRow(
        TrackGenre genre,
        MusicLibraryBackupTrack track)
    {
        // Early native backups could contain Sounds & Other rows exported as Other.
        return genre == TrackGenre.Other
            && string.IsNullOrWhiteSpace(track.Composer)
            && string.IsNullOrWhiteSpace(track.PerformedBy);
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmedValue) ? null : trimmedValue;
    }

    private static void AssignMissingTrackIndexes(Disc disc)
    {
        var nextTrackIndex = disc.Tracks
            .Where(track => track.TrackIndex > 0)
            .Select(track => track.TrackIndex)
            .DefaultIfEmpty(0)
            .Max() + 1;

        foreach (var track in disc.Tracks.Where(track => track.TrackIndex <= 0))
        {
            track.TrackIndex = nextTrackIndex++;
        }
    }

    private sealed class IncrementalImportPlan
    {
        public IncrementalImportPlan(
            MusicLibraryBackupDocument document,
            IReadOnlyDictionary<int, Disc> existingDiscsByDiscIndex)
        {
            Document = document;
            ExistingDiscsByDiscIndex = existingDiscsByDiscIndex;
        }

        public MusicLibraryBackupDocument Document { get; }

        public IReadOnlyDictionary<int, Disc> ExistingDiscsByDiscIndex { get; }

        public List<IncrementalDiscImport> AddedDiscs { get; } = [];

        public List<IncrementalDiscUpdate> UpdatedDiscs { get; } = [];

        public List<IncrementalTrackImport> AddedTracks { get; } = [];

        public List<IncrementalTrackUpdate> UpdatedTracks { get; } = [];

        public int SkippedDiscCount { get; set; }

        public int SkippedTrackCount { get; set; }

        public Disc? FindExistingDisc(int discIndex)
        {
            return ExistingDiscsByDiscIndex.TryGetValue(discIndex, out var existingDisc)
                ? existingDisc
                : null;
        }

        public MusicLibraryBackupImportResult ToResult()
        {
            return new MusicLibraryBackupImportResult(
                AddedDiscs.Count,
                UpdatedDiscs.Count,
                AddedTracks.Count,
                UpdatedTracks.Count,
                SkippedDiscCount,
                SkippedTrackCount);
        }

        public int NextDiscIndexAfterImportedDiscs()
        {
            var highestDiscIndex = AddedDiscs.Select(disc => disc.Source.DiscIndex)
                .Concat(UpdatedDiscs.Select(disc => disc.Source.DiscIndex))
                .DefaultIfEmpty(0)
                .Max();

            return highestDiscIndex + 1;
        }
    }

    private readonly record struct TrackKey(int DiscIndex, int TrackIndex);

    private sealed record IncrementalDiscImport(
        MusicLibraryBackupDisc Source,
        DateTime LastModifiedUtc);

    private sealed record IncrementalDiscUpdate(
        MusicLibraryBackupDisc Source,
        Disc ExistingDisc,
        DateTime LastModifiedUtc);

    private sealed record IncrementalTrackImport(
        MusicLibraryBackupDisc SourceDisc,
        MusicLibraryBackupTrack SourceTrack,
        DateTime LastModifiedUtc);

    private sealed record IncrementalTrackUpdate(
        MusicLibraryBackupDisc SourceDisc,
        MusicLibraryBackupTrack SourceTrack,
        Track ExistingTrack,
        DateTime LastModifiedUtc)
    {
        public IncrementalTrackImport ToImport()
        {
            return new IncrementalTrackImport(
                SourceDisc,
                SourceTrack,
                LastModifiedUtc);
        }
    }
}
