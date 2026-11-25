using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Applies Application's row inclusion, labels, and grouping rules to saved catalog data.
internal static class LibraryViewProjector
{
    // Builds the bounded disc-level result for browse consumers that need summaries.
    public static IReadOnlyCollection<DiscSummary> BuildSummaries(
        IEnumerable<Disc> discs,
        LibraryViewMode viewMode)
    {
        return ApplyViewOrdering(discs, viewMode)
            .Take(200)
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

    // Materializes a complete set of projected rows for a view.
    public static IReadOnlyCollection<LibraryViewRow> BuildRows(
        IEnumerable<Disc> discs,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        IReadOnlySet<int>? destinations = null)
    {
        return EnumerateRows(discs, viewMode, viewName, genreFilter, destinations)
            .ToArray();
    }

    // Streams projection in the view's logical order and includes verified destination discs under the matching rules.
    public static IEnumerable<LibraryViewRow> EnumerateRows(
        IEnumerable<Disc> discs,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        IReadOnlySet<int>? destinations = null)
    {
        return ApplyViewOrdering(discs, viewMode)
            .SelectMany(disc => BuildRows(disc, viewMode, viewName, genreFilter, destinations?.Contains(disc.Id) == true));
    }

    // Projects the lean Music index fields using the same disc and inner headings as the general path.
    public static LibraryViewRow BuildMusicIndexRow(CatalogTrackRow row)
    {
        return new LibraryViewRow(
            row.DiscId,
            row.TrackId,
            row.DiscIndex,
            row.DiscTitle,
            $"{row.DiscIndex}: {row.DiscTitle}",
            MusicIndexDisplayOrder.GetSubcategory(row.Composer, row.PerformedBy),
            row.TrackTitle,
            row.Opus,
            row.Conductor,
            row.Orchestra,
            row.PerformedBy,
            FormatGenre(row.Genre));
    }

    private static IEnumerable<LibraryViewRow> BuildRows(
        Disc disc,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        bool isDestination)
    {
        if (IsModernGenreFilter(genreFilter))
        {
            if (viewMode == LibraryViewMode.AllDiscs || ShouldIncludeModernRow(disc, viewMode, genreFilter))
            {
                yield return BuildModernRow(disc, viewMode, genreFilter);
            }

            yield break;
        }

        var orderedTracks = disc.Tracks.OrderBy(track => track.Id);
        var tracks = isDestination ? orderedTracks : ApplyTrackGenreFilter(orderedTracks, genreFilter);

        foreach (var track in tracks)
        {
            var category = BuildCategory(disc, track, viewMode);

            if (!ShouldIncludeTrack(track, viewMode, category)
                || (isDestination && !HasDestinationGroupingData(disc, track, viewMode, viewName)))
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
                track.PerformedBy,
                FormatGenre(track.Genre));
    }
    }

    private static bool HasDestinationGroupingData(Disc disc, Track track, LibraryViewMode viewMode, string viewName)
    {
        if (viewName == "composer - disc title")
        {
            return !string.IsNullOrWhiteSpace(disc.Title);
        }

        return viewMode is not (LibraryViewMode.ByMusicTitle or LibraryViewMode.ByComposerTitle)
            || !string.IsNullOrWhiteSpace(track.Title);
    }

    private static LibraryViewRow BuildModernRow(Disc disc, LibraryViewMode viewMode, string? genreFilter)
    {
        var firstTrack = GetRepresentativeModernTrack(disc, genreFilter);
        var performer = ResolveModernPerformer(firstTrack?.PerformedBy, firstTrack?.Composer);

        return new LibraryViewRow(
            disc.Id,
            firstTrack?.Id,
            disc.DiscIndex,
            disc.Title,
            viewMode == LibraryViewMode.ByPerformer && IsKnownPerformer(performer) ? performer! : string.Empty,
            null,
            disc.Title,
            null,
            null,
            null,
            performer,
            firstTrack is null ? string.Empty : FormatGenre(firstTrack.Genre));
    }

    private static string? ResolveModernPerformer(string? performedBy, string? composer)
    {
        return string.IsNullOrWhiteSpace(performedBy)
            ? composer
            : performedBy;
    }

    private static bool ShouldIncludeModernRow(Disc disc, LibraryViewMode viewMode, string? genreFilter)
    {
        var row = BuildModernRow(disc, viewMode, genreFilter);
        return !RequiresCategory(viewMode)
            || !string.IsNullOrWhiteSpace(row.Category);
    }

    private static Track? GetRepresentativeModernTrack(Disc disc, string? genreFilter)
    {
        var orderedTracks = disc.Tracks.OrderBy(track => track.Id).ToArray();

        if (!string.IsNullOrWhiteSpace(genreFilter)
            && EnumDisplay.TryParseTrackGenre(genreFilter, out var parsedGenre))
        {
            return orderedTracks.FirstOrDefault(track => track.Genre == parsedGenre)
                ?? orderedTracks.FirstOrDefault();
        }

        return orderedTracks.FirstOrDefault();
    }

    private static bool ShouldIncludeTrack(Track track, LibraryViewMode viewMode, string category)
    {
        if (RequiresCategory(viewMode) && string.IsNullOrWhiteSpace(category))
        {
            return false;
        }

        return viewMode switch
        {
            LibraryViewMode.ByPerformer => IsKnownPerformer(track.PerformedBy),
            LibraryViewMode.ByConductor => !string.IsNullOrWhiteSpace(track.Conductor),
            LibraryViewMode.ByOrchestra => !string.IsNullOrWhiteSpace(track.Orchestra),
            _ => true
        };
    }

    private static bool RequiresCategory(LibraryViewMode viewMode)
    {
        return viewMode is LibraryViewMode.ByPerformer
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

        return IsModernGenre(firstGenre);
    }

    private static bool IsModernGenreFilter(string? genreFilter)
    {
        return !string.IsNullOrWhiteSpace(genreFilter)
            && EnumDisplay.TryParseTrackGenre(genreFilter, out var parsedGenre)
            && IsModernGenre(parsedGenre);
    }

    private static IEnumerable<Track> ApplyTrackGenreFilter(
        IEnumerable<Track> tracks,
        string? genreFilter)
    {
        if (string.IsNullOrWhiteSpace(genreFilter)
            || !EnumDisplay.TryParseTrackGenre(genreFilter, out var parsedGenre)
            || IsModernGenre(parsedGenre))
        {
            return tracks;
        }

        return tracks.Where(track => track.Genre == parsedGenre);
    }

    private static bool IsModernGenre(TrackGenre genre)
    {
        return genre is TrackGenre.Christmas
            or TrackGenre.Compilations
            or TrackGenre.Ethnic
            or TrackGenre.Folk
            or TrackGenre.HeavyMetal
            or TrackGenre.JazzNeo
            or TrackGenre.Modern
            or TrackGenre.MusicalPlays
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
            LibraryViewMode.ByPerformer => IsKnownPerformer(track.PerformedBy)
                ? FormatPerformerCategory(track.PerformedBy) ?? string.Empty
                : string.Empty,
            LibraryViewMode.ByConductor => track.Conductor ?? string.Empty,
            LibraryViewMode.ByOrchestra => track.Orchestra ?? string.Empty,
            LibraryViewMode.ByComposer => FormatComposerName(track.Composer),
            LibraryViewMode.ByComposerTitle => FormatComposerName(track.Composer),
            LibraryViewMode.ByInstrument => ExtractInstrumentCategory(FirstLine(track.PerformedBy)) ?? string.Empty,
            _ => LibraryIndexGroupingProjector.Build(
                disc.DiscIndex,
                disc.Title,
                track.Composer,
                track.PerformedBy,
                null).Category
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

            return LibraryIndexGroupingProjector.Build(
                disc.DiscIndex,
                disc.Title,
                track.Composer,
                track.PerformedBy,
                genreFilter).Subcategory;
        }

        return viewName switch
        {
            "performed by" or "conductor" or "instrument" or "orchestra" => FormatComposerSubcategory(track.Composer, genreFilter),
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

    private static bool IsKnownPerformer(string? value)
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

    private static string FormatComposerName(string? value) =>
        LibraryIndexGroupingProjector.FormatComposerName(value);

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
        return EnumDisplay.FromTrackGenre(genre);
    }

    private static IOrderedEnumerable<Disc> ApplyViewOrdering(IEnumerable<Disc> discs, LibraryViewMode viewMode)
    {
        return viewMode switch
        {
            LibraryViewMode.ByGenre => discs
                .OrderBy(disc => disc.Tracks.Select(track => track.Genre).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByComposer => discs
                .OrderBy(disc => disc.Tracks.Select(track => track.Composer).FirstOrDefault())
                .ThenBy(disc => disc.Tracks.Select(track => track.Opus).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByComposerTitle => discs
                .OrderBy(disc => disc.Tracks.Select(track => track.Composer).FirstOrDefault())
                .ThenBy(disc => disc.Tracks.Select(track => track.Title).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByPerformer => discs
                .OrderBy(disc => disc.Tracks.Select(track => track.PerformedBy).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByDiscTitle => discs
                .OrderBy(disc => disc.Title)
                .ThenBy(disc => disc.Id),
            LibraryViewMode.ByMusicTitle => discs
                .OrderBy(disc => disc.Tracks.Select(track => track.Title).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByConductor => discs
                .OrderBy(disc => disc.Tracks.Select(track => track.Conductor).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByOrchestra => discs
                .OrderBy(disc => disc.Tracks.Select(track => track.Orchestra).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            LibraryViewMode.ByInstrument => discs
                .OrderBy(disc => disc.Tracks.Select(track => track.PerformedBy).FirstOrDefault())
                .ThenBy(disc => disc.Title),
            _ => discs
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
            LibraryViewMode.ByPerformer => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => track.PerformedBy)
                .FirstOrDefault() ?? string.Empty,
            LibraryViewMode.ByDiscTitle => disc.Title,
            LibraryViewMode.ByMusicTitle => disc.Tracks
                .OrderBy(track => track.Id)
                .Select(track => string.IsNullOrWhiteSpace(disc.FiledUnder)
                    ? track.Title
                    : $"{disc.FiledUnder} / {track.Title}")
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
