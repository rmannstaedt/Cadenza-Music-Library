using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.ViewModels;

public sealed record FolderTreeRowViewModel(
    int? DiscId,
    int DiscIndex,
    int? TrackId,
    int? TrackIndex,
    string DiscTitle,
    string Title,
    string Genre,
    string Root,
    string FolderPath,
    string FilePath,
    string Format,
    string Status,
    AudioTrackLocationObservation? Location)
{
    public string DiscIndexText => DiscIndex > 0 ? DiscIndex.ToString("D4") : string.Empty;

    public LibraryViewRow? ToLibraryViewRow()
    {
        if (!DiscId.HasValue || !TrackId.HasValue)
        {
            return null;
        }

        return new LibraryViewRow(
            DiscId.Value,
            TrackId.Value,
            DiscIndex,
            DiscTitle,
            Genre,
            null,
            Title,
            null,
            null,
            null,
            null,
            Genre);
    }
}
