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

    public string? StatusExplanation => LocationStatus switch
    {
        AudioLocationStatus.Unknown =>
            "Unknown: Music Library has no usable classification for this filepath observation.",
        AudioLocationStatus.Unverified =>
            "Unverified: This path came from imported or restored database evidence and has not yet been confirmed by a successful scan on this workstation.",
        AudioLocationStatus.Known =>
            "Known: The folder or file was found during a successful filesystem scan.",
        AudioLocationStatus.Conflict =>
            "Conflict: This filepath observation conflicts with other identity evidence and is not treated as active inventory.",
        AudioLocationStatus.Stale =>
            "Stale: Music Library retained this older path observation after its catalog association or imported inventory became obsolete. The path may still exist, but it is not active inventory. Refresh may resolve it; Forget selected removes only the database observation.",
        AudioLocationStatus.Missing =>
            "Missing: Music Library remembers this path from an earlier scan, but the most recent completed scan that checked it did not find it on disk. The folder or file may have been moved, renamed, or deleted. Refresh checks again; Forget selected removes only the database observation.",
        AudioLocationStatus.Ambiguous =>
            "Ambiguous: The folder name did not provide one unambiguous Disc ID, so the scanner did not add it as active inventory.",
        AudioLocationStatus.Excluded =>
            "Excluded: This path is intentionally outside the scanned inventory and was not examined.",
        AudioLocationStatus.UnavailableRoot =>
            "Unavailable root: The configured storage root could not be reached or enumerated. Existing database observations were retained; this scan does not prove that their folders or files are missing.",
        _ => null
    };

    public bool HasTrailingViewportReserve { get; init; }
}
