using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Services;

// Defines the default unsearched Music index ordering used by the saved positions and the view.
public static class MusicIndexDisplayOrder
{
    // Versions saved positions by the sort rules and the effective culture's comparison data.
    public static byte[] CreateVersion(CultureInfo culture)
    {
        var comparison = culture.CompareInfo.Version;
        var version = FormattableString.Invariant($"Music/index/1|{culture.Name}|{comparison.FullVersion}|{comparison.SortId:D}");
        return SHA256.HashData(Encoding.UTF8.GetBytes(version));
    }

    internal static string? GetSubcategory(string? composer, string? performedBy) =>
        string.IsNullOrWhiteSpace(composer) ? performedBy : composer;

    // A disc's group headings follow the sorted rows and each exact heading stays contiguous.
    public static IEnumerable<Track> OrderDiscTracks(IEnumerable<Track> tracks, CultureInfo culture)
    {
        var comparer = StringComparer.Create(culture, ignoreCase: false);
        return tracks.Select(track => new
            {
                Track = track,
                Subcategory = GetSubcategory(track.Composer, track.PerformedBy),
                TitleKey = LibraryViewRow.CreateNaturalSortKey(track.Title, ignoreWhitespace: false),
                OpusKey = LibraryViewRow.CreateNaturalSortKey(track.Opus, ignoreWhitespace: true)
            })
            .OrderBy(row => row.Subcategory, comparer)
            .ThenBy(row => row.TitleKey, comparer)
            .ThenBy(row => row.OpusKey, comparer)
            .ThenBy(row => row.Track.TrackIndex)
            .ThenBy(row => row.Track.Id)
            .GroupBy(row => row.Subcategory, StringComparer.Ordinal)
            .SelectMany(group => group.Select(row => row.Track));
    }
}
