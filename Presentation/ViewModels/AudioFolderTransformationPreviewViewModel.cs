using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class AudioFolderTransformationPreviewViewModel : ObservableObject
{
    private AudioFolderTransformationPreviewEntryViewModel? selectedEntry;

    public AudioFolderTransformationPreviewViewModel(AudioFolderTransformationPlan plan)
    {
        Plan = plan;
        Entries = plan.Entries
            .Select(entry => new AudioFolderTransformationPreviewEntryViewModel(entry))
            .ToArray();
        selectedEntry = Entries.FirstOrDefault();
        Title = plan.Target == AudioFolderTransformationTarget.TrailingHash
            ? "Preview conversion to #dddd format"
            : "Preview conversion to leading dddd format";
        Summary = $"{plan.AcceptedCount} accepted, {plan.RejectedCount} rejected — preview only; no folders will be changed";
    }

    public AudioFolderTransformationPlan Plan { get; }

    public string Title { get; }

    public string Summary { get; }

    public IReadOnlyCollection<AudioFolderTransformationPreviewEntryViewModel> Entries { get; }

    public AudioFolderTransformationPreviewEntryViewModel? SelectedEntry
    {
        get => selectedEntry;
        set => SetProperty(ref selectedEntry, value);
    }
}

public sealed class AudioFolderTransformationPreviewEntryViewModel
{
    public AudioFolderTransformationPreviewEntryViewModel(AudioFolderTransformationPlanEntry entry)
    {
        Entry = entry;
        Status = entry.IsAccepted ? "Accepted" : "Rejected";
        DiscIdentity = entry.ObservedDiscIndex > 0
            ? entry.ObservedDiscIndex.ToString("D4") + entry.Identity?.SegmentSuffix
            : string.Empty;
        RootRole = entry.RootRole.ToString();
        Warnings = entry.Warnings.Count == 0 ? "none" : string.Join(Environment.NewLine, entry.Warnings);
        RejectionReasons = entry.IsAccepted ? "none" : string.Join(Environment.NewLine, entry.RejectionReasons);
        PathLengths = $"Folder component {entry.SourceComponentLength} → {entry.TargetComponentLength}; "
            + $"longest path {entry.LongestSourcePathLength} → {entry.LongestTargetPathLength}";
    }

    public AudioFolderTransformationPlanEntry Entry { get; }

    public string Status { get; }

    public string DiscIdentity { get; }

    public string EntryId => Entry.EntryId;

    public string CatalogIdentity => Entry.CatalogDiscId.HasValue
        ? $"Catalog record {Entry.CatalogDiscId.Value}; Disc ID {DiscIdentity}"
        : $"No catalog association; observed Disc ID {DiscIdentity}";

    public string RootRole { get; }

    public string SourcePath => Entry.SourcePath;

    public string TargetPath => Entry.TargetPath;

    public IReadOnlyCollection<string> PhysicalFilePaths => Entry.PhysicalFilePaths;

    public string Warnings { get; }

    public string RejectionReasons { get; }

    public string PathLengths { get; }

    public string InventoryFingerprint => Entry.InventoryFingerprint;
}

public sealed class AudioFolderTransformationPreviewRequestedEventArgs : EventArgs
{
    public AudioFolderTransformationPreviewRequestedEventArgs(
        AudioFolderTransformationPreviewViewModel preview)
    {
        Preview = preview;
    }

    public AudioFolderTransformationPreviewViewModel Preview { get; }
}
