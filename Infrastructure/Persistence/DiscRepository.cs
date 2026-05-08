using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class DiscRepository : IDiscRepository
{
    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;

    public DiscRepository(IDbContextFactory<MusicLibraryDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    public async Task<bool> HasAnyAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Discs.AnyAsync(cancellationToken);
    }

    public async Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
    {
        var discList = discs.ToList();

        if (discList.Count == 0)
        {
            return;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Discs.AddRangeAsync(discList, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
    {
        var discList = discs.ToList();

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            dbContext.Tracks.RemoveRange(dbContext.Tracks);
            dbContext.Discs.RemoveRange(dbContext.Discs);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (discList.Count > 0)
            {
                await dbContext.Discs.AddRangeAsync(discList, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        });
    }

    public async Task<IReadOnlyCollection<DiscSummary>> SearchAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = ApplyFilters(dbContext.Discs.AsNoTracking(), searchText, genreFilter);

        var discs = await ApplyViewOrdering(query, viewMode)
            .Include(disc => disc.Tracks)
            .Take(200)
            .ToArrayAsync(cancellationToken);

        return discs
            .Select(disc => new DiscSummary(
                disc.Id,
                disc.DiscIndex,
                disc.Title,
                disc.Label,
                EnumDisplay.FromDiscQuality(disc.Quality),
                BuildViewDetail(disc, viewMode),
                disc.Tracks.Count))
            .ToArray();
    }

    public async Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = ApplyFilters(dbContext.Discs.AsNoTracking(), searchText, genreFilter);
        var discs = await ApplyViewOrdering(query, viewMode)
            .Include(disc => disc.Tracks)
            .ToArrayAsync(cancellationToken);

        return discs
            .SelectMany(disc => BuildRows(disc, viewMode, viewName, genreFilter))
            .ToArray();
    }

    public async Task<DiscEditorModel?> GetForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var disc = await dbContext.Discs
            .AsNoTracking()
            .Include(candidate => candidate.Tracks)
            .SingleOrDefaultAsync(candidate => candidate.Id == discId, cancellationToken);

        if (disc is null)
        {
            return null;
        }

        var model = new DiscEditorModel
        {
            Id = disc.Id,
            DiscIndex = disc.DiscIndex,
            Title = disc.Title,
            Label = disc.Label,
            Quality = EnumDisplay.FromDiscQuality(disc.Quality),
            NotesMarkdown = disc.NotesMarkdown
        };

        foreach (var track in disc.Tracks.OrderBy(track => track.Id))
        {
            model.Tracks.Add(new TrackEditorModel
            {
                Id = track.Id,
                DiscId = track.DiscId,
                Genre = EnumDisplay.FromTrackGenre(track.Genre),
                Composer = track.Composer,
                Opus = track.Opus,
                Title = track.Title,
                Conductor = track.Conductor,
                Orchestra = track.Orchestra,
                Artist = track.Artist,
                FiledUnder = track.FiledUnder,
                PerformedBy = track.PerformedBy,
                NotesMarkdown = track.NotesMarkdown
            });
        }

        return model;
    }

    public async Task UpdateDiscAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.Discs
            .Include(candidate => candidate.Tracks)
            .SingleOrDefaultAsync(candidate => candidate.Id == disc.Id, cancellationToken);

        if (entity is null)
        {
            throw new InvalidOperationException("The selected disc no longer exists.");
        }

        if (await dbContext.Discs.AnyAsync(
                candidate => candidate.Id != disc.Id && candidate.DiscIndex == disc.DiscIndex,
                cancellationToken))
        {
            throw new MusicLibraryValidationException(new[] { "Disc id must be unique." });
        }

        entity.DiscIndex = disc.DiscIndex;
        entity.Title = disc.Title.Trim();
        entity.Label = disc.Label.Trim();
        entity.Quality = EnumDisplay.ToDiscQuality(disc.Quality);
        entity.NotesMarkdown = disc.NotesMarkdown;

        foreach (var trackModel in disc.Tracks)
        {
            var track = entity.Tracks.SingleOrDefault(candidate => candidate.Id == trackModel.Id);

            if (track is null)
            {
                continue;
            }

            track.Genre = EnumDisplay.ToTrackGenre(trackModel.Genre);
            track.Composer = trackModel.Composer.Trim();
            track.Opus = NormalizeOptional(trackModel.Opus);
            track.Title = trackModel.Title.Trim();
            track.Conductor = NormalizeOptional(trackModel.Conductor);
            track.Orchestra = NormalizeOptional(trackModel.Orchestra);
            track.Artist = NormalizeOptional(trackModel.Artist);
            track.FiledUnder = NormalizeOptional(trackModel.FiledUnder);
            track.PerformedBy = NormalizeOptional(trackModel.PerformedBy);
            track.NotesMarkdown = trackModel.NotesMarkdown;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmedValue) ? null : trimmedValue;
    }

    private static IQueryable<Disc> ApplyFilters(
        IQueryable<Disc> query,
        string? searchText,
        string? genreFilter)
    {
        var trimmedSearchText = searchText?.Trim();
        var hasGenreFilter = Enum.TryParse<TrackGenre>(genreFilter, ignoreCase: true, out var parsedGenreFilter);

        if (hasGenreFilter)
        {
            query = query.Where(disc => disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        if (!string.IsNullOrWhiteSpace(trimmedSearchText))
        {
            query = query.Where(disc =>
                disc.DiscIndex.ToString().Contains(trimmedSearchText)
                || disc.Title.Contains(trimmedSearchText)
                || disc.Label.Contains(trimmedSearchText)
                || disc.Tracks.Any(track =>
                    track.Title.Contains(trimmedSearchText)
                    || track.Composer.Contains(trimmedSearchText)
                    || (track.Artist != null && track.Artist.Contains(trimmedSearchText))
                    || (track.FiledUnder != null && track.FiledUnder.Contains(trimmedSearchText))
                    || (track.PerformedBy != null && track.PerformedBy.Contains(trimmedSearchText))));
        }

        return query;
    }

    private static IEnumerable<LibraryViewRow> BuildRows(
        Disc disc,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter)
    {
        if (IsModernGenreFilter(genreFilter) && IsModernGenre(disc))
        {
            if (ShouldIncludeModernRow(disc, viewMode))
            {
                yield return BuildModernRow(disc, viewMode);
            }

            yield break;
        }

        foreach (var track in disc.Tracks.OrderBy(track => track.Id))
        {
            var category = BuildCategory(disc, track, viewMode);

            if (!ShouldIncludeTrack(track, viewMode, category))
            {
                continue;
            }

            yield return new LibraryViewRow(
                disc.Id,
                track.Id,
                disc.DiscIndex,
                disc.Title,
                category,
                BuildSubcategory(disc, track, viewMode, viewName, genreFilter),
                track.Title,
                track.Opus,
                track.Conductor,
                track.Orchestra,
                track.Artist ?? track.PerformedBy,
                FormatGenre(track.Genre));
        }
    }

    private static LibraryViewRow BuildModernRow(Disc disc, LibraryViewMode viewMode)
    {
        var firstTrack = disc.Tracks.OrderBy(track => track.Id).FirstOrDefault();
        var artist = firstTrack?.Artist;

        return new LibraryViewRow(
            disc.Id,
            firstTrack?.Id,
            disc.DiscIndex,
            disc.Title,
            viewMode == LibraryViewMode.ByArtist && IsKnownArtist(artist) ? artist! : string.Empty,
            null,
            disc.Title,
            null,
            null,
            null,
            artist,
            firstTrack is null ? string.Empty : FormatGenre(firstTrack.Genre));
    }

    private static bool ShouldIncludeModernRow(Disc disc, LibraryViewMode viewMode)
    {
        var row = BuildModernRow(disc, viewMode);
        return !RequiresCategory(viewMode)
            || !string.IsNullOrWhiteSpace(row.Category);
    }

    private static bool ShouldIncludeTrack(Track track, LibraryViewMode viewMode, string category)
    {
        if (RequiresCategory(viewMode) && string.IsNullOrWhiteSpace(category))
        {
            return false;
        }

        return viewMode switch
        {
            LibraryViewMode.ByArtist => IsKnownArtist(track.Artist),
            LibraryViewMode.ByConductor => !string.IsNullOrWhiteSpace(track.Conductor),
            LibraryViewMode.ByOrchestra => !string.IsNullOrWhiteSpace(track.Orchestra),
            _ => true
        };
    }

    private static bool RequiresCategory(LibraryViewMode viewMode)
    {
        return viewMode is LibraryViewMode.ByArtist
            or LibraryViewMode.ByConductor
            or LibraryViewMode.ByOrchestra
            or LibraryViewMode.ByComposer
            or LibraryViewMode.ByComposerTitle
            or LibraryViewMode.ByInstrument;
    }

    private static bool IsModernGenre(Disc disc)
    {
        var firstGenre = disc.Tracks
            .OrderBy(track => track.Id)
            .Select(track => track.Genre)
            .FirstOrDefault();

        return firstGenre is TrackGenre.Christmas
            or TrackGenre.Compilations
            or TrackGenre.Ethnic
            or TrackGenre.Folk
            or TrackGenre.HeavyMetal
            or TrackGenre.JazzNeo
            or TrackGenre.Modern
            or TrackGenre.MusicalPlays
            or TrackGenre.Neoclassical
            or TrackGenre.NewAge
            or TrackGenre.Russian
            or TrackGenre.SingerSongwriter
            or TrackGenre.SoundsOther
            or TrackGenre.Techno;
    }

    private static bool IsModernGenreFilter(string? genreFilter)
    {
        return Enum.TryParse<TrackGenre>(genreFilter, ignoreCase: true, out var parsedGenre)
            && parsedGenre is TrackGenre.Christmas
                or TrackGenre.Compilations
                or TrackGenre.Ethnic
                or TrackGenre.Folk
                or TrackGenre.HeavyMetal
                or TrackGenre.JazzNeo
                or TrackGenre.Modern
                or TrackGenre.MusicalPlays
                or TrackGenre.Neoclassical
                or TrackGenre.NewAge
                or TrackGenre.Russian
                or TrackGenre.SingerSongwriter
                or TrackGenre.SoundsOther
                or TrackGenre.Techno;
    }

    private static string BuildCategory(Disc disc, Track track, LibraryViewMode viewMode)
    {
        return viewMode switch
        {
            LibraryViewMode.ByArtist => IsKnownArtist(track.Artist)
                ? FormatPerformerCategory(track.Artist) ?? string.Empty
                : string.Empty,
            LibraryViewMode.ByConductor => track.Conductor ?? string.Empty,
            LibraryViewMode.ByOrchestra => track.Orchestra ?? string.Empty,
            LibraryViewMode.ByComposer => FormatComposerName(track.Composer),
            LibraryViewMode.ByComposerTitle => FormatComposerName(track.Composer),
            LibraryViewMode.ByInstrument => ExtractInstrumentCategory(FirstLine(track.PerformedBy)) ?? string.Empty,
            _ => $"{disc.DiscIndex}: {disc.Title}"
        };
    }

    private static string? BuildSubcategory(
        Disc disc,
        Track track,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter)
    {
        if (viewMode == LibraryViewMode.AllDiscs)
        {
            if (IsModernGenreFilter(genreFilter))
            {
                return null;
            }

            return string.IsNullOrWhiteSpace(track.Composer)
                ? track.Artist
                : FormatComposerSubcategory(track.Composer, genreFilter);
        }

        return viewName switch
        {
            "artist" or "conductor" or "instrument" or "orchestra" => FormatComposerSubcategory(track.Composer, genreFilter),
            "composer - disc title" => disc.Title,
            _ => null
        };
    }

    private static string? FirstLine(string? value)
    {
        return value?
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .FirstOrDefault(line => !string.IsNullOrWhiteSpace(line));
    }

    private static string? FormatPerformerCategory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var parts = value.Split(',', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[1])
            ? $"{parts[0]} ({parts[1]})"
            : value;
    }

    private static bool IsKnownArtist(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalizedValue = value.Trim();

        if ((normalizedValue.StartsWith('(') && normalizedValue.EndsWith(')'))
            || (normalizedValue.StartsWith('<') && normalizedValue.EndsWith('>')))
        {
            normalizedValue = normalizedValue[1..^1].Trim();
        }

        return !normalizedValue.Equals("various", StringComparison.OrdinalIgnoreCase)
            && !normalizedValue.Equals("traditional", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatComposerName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmedValue = value.Trim();

        if (trimmedValue.Contains(',', StringComparison.Ordinal))
        {
            return trimmedValue;
        }

        var parts = trimmedValue.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return parts.Length < 2
            ? trimmedValue
            : $"{parts[^1]}, {string.Join(' ', parts.Take(parts.Length - 1))}";
    }

    private static string FormatComposerSubcategory(string? value, string? genreFilter)
    {
        return string.IsNullOrWhiteSpace(genreFilter)
            ? value ?? string.Empty
            : FormatComposerName(value);
    }

    private static string? ExtractInstrumentCategory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var firstPerformer = value.Split(';', 2, StringSplitOptions.TrimEntries)[0];
        var parts = firstPerformer.Split(',', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[1])
            ? parts[1]
            : null;
    }

    private static string FormatGenre(TrackGenre genre)
    {
        var display = EnumDisplay.FromTrackGenre(genre);
        return string.IsNullOrWhiteSpace(display) ? string.Empty : display.ToLowerInvariant();
    }

    private static IOrderedQueryable<Disc> ApplyViewOrdering(IQueryable<Disc> query, LibraryViewMode viewMode)
    {
        return viewMode switch
        {
            LibraryViewMode.ByGenre => query
                .OrderBy(disc => disc.Tracks.Select(track => track.Genre).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByComposer => query
                .OrderBy(disc => disc.Tracks.Select(track => track.Composer).FirstOrDefault())
                .ThenBy(disc => disc.Tracks.Select(track => track.Opus).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByComposerTitle => query
                .OrderBy(disc => disc.Tracks.Select(track => track.Composer).FirstOrDefault())
                .ThenBy(disc => disc.Tracks.Select(track => track.Title).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByArtist => query
                .OrderBy(disc => disc.Tracks.Select(track => track.Artist).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByDiscTitle => query
                .OrderBy(disc => disc.Title)
                .ThenBy(disc => disc.Id),
            LibraryViewMode.ByMusicTitle => query
                .OrderBy(disc => disc.Tracks.Select(track => track.Title).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByConductor => query
                .OrderBy(disc => disc.Tracks.Select(track => track.Conductor).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByOrchestra => query
                .OrderBy(disc => disc.Tracks.Select(track => track.Orchestra).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByInstrument => query
                .OrderBy(disc => disc.Tracks.Select(track => track.PerformedBy).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            _ => query
                .OrderBy(disc => disc.Title)
                .ThenBy(disc => disc.Id)
        };
    }

    private static string BuildViewDetail(Disc disc, LibraryViewMode viewMode)
    {
        return viewMode switch
        {
            LibraryViewMode.ByGenre => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => EnumDisplay.FromTrackGenre(track.Genre))
                .FirstOrDefault() ?? string.Empty,
            LibraryViewMode.ByComposer => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => string.IsNullOrWhiteSpace(track.Opus)
                    ? track.Composer
                    : $"{track.Composer} / {track.Opus}")
                .FirstOrDefault() ?? string.Empty,
            LibraryViewMode.ByComposerTitle => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => $"{track.Composer} / {track.Title}")
                .FirstOrDefault() ?? string.Empty,
            LibraryViewMode.ByArtist => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => track.Artist ?? track.PerformedBy)
                .FirstOrDefault() ?? string.Empty,
            LibraryViewMode.ByDiscTitle => disc.Title,
            LibraryViewMode.ByMusicTitle => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => string.IsNullOrWhiteSpace(track.FiledUnder)
                    ? track.Title
                    : $"{track.FiledUnder} / {track.Title}")
                .FirstOrDefault() ?? string.Empty,
            LibraryViewMode.ByConductor => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => track.Conductor)
                .FirstOrDefault() ?? string.Empty,
            LibraryViewMode.ByOrchestra => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => track.Orchestra)
                .FirstOrDefault() ?? string.Empty,
            LibraryViewMode.ByInstrument => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => track.PerformedBy)
                .FirstOrDefault() ?? string.Empty,
            _ => string.IsNullOrWhiteSpace(disc.Label)
                ? EnumDisplay.FromDiscQuality(disc.Quality)
                : disc.Label
        };
    }
}
