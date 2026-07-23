using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Presentation.ViewModels;

public sealed record FolderTreeRowViewModel(
    int? DiscId,
    int DiscIndex,
    int? PhysicalTrackIndex,
    string DiscTitle,
    string DiscSummary,
    string Root,
    string FolderPath,
    string FilePath,
    string Status,
    AudioFileLocationObservation? Location,
    string Category = "",
    string? FolderCategory = null,
    AudioFolderNamingFormat? FolderNamingFormat = null,
    AudioLocationStatus? LocationStatus = null,
    AudioDiscLocationObservation? DiscLocation = null)
{
    public string DiscIndexText => DiscIndex > 0 ? DiscIndex.ToString("D4") : string.Empty;

    public bool HasTrailingViewportReserve { get; init; }
}
