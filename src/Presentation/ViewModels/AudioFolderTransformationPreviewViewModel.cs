using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Presents an inspected rename plan and updates each row as approved entries are executed or reversed.
public sealed class AudioFolderTransformationPreviewViewModel : ObservableObject
{
    private readonly Func<IReadOnlyCollection<string>, Task<AudioFolderTransformationExecutionResult?>>? executeAsync;
    private readonly Func<Guid, Task<AudioFolderTransformationPreviewViewModel>>? createReversePreviewAsync;
    private AudioFolderTransformationPreviewEntryViewModel? selectedEntry;
    private IReadOnlyCollection<AudioFolderTransformationAffectedFileGroupViewModel> affectedFileGroups = [];
    private AudioFolderTransformationExecutionResult? executionResult;
    private string summary;
    private bool isExecuting;
    private bool executionBlocked;

    // Builds the preview from an immutable plan and binds the optional execution and reverse-preview actions.
    public AudioFolderTransformationPreviewViewModel(
        AudioFolderTransformationPlan plan,
        Func<IReadOnlyCollection<string>, Task<AudioFolderTransformationExecutionResult?>>? executeAsync = null,
        Func<Guid, Task<AudioFolderTransformationPreviewViewModel>>? createReversePreviewAsync = null,
        AudioTierLabels? tierLabels = null)
    {
        Plan = plan;
        this.executeAsync = executeAsync;
        this.createReversePreviewAsync = createReversePreviewAsync;
        Entries = plan.Entries
            .Select(entry => new AudioFolderTransformationPreviewEntryViewModel(entry, tierLabels ?? AudioTierLabels.Default))
            .ToArray();
        Title = plan.Target == AudioFolderTransformationTarget.TrailingHash
            ? "Preview conversion to #dddd format"
            : "Preview conversion to leading dddd format";
        summary = $"{plan.AcceptedCount} ready, {plan.RejectedCount} blocked";
        RefreshAffectedFiles();
        PerformRenameCommand = new AsyncRelayCommand(
            PerformRenameAsync,
            CanPerformRename,
            HandleExecutionFailure);
        PreviewReverseCommand = new AsyncRelayCommand(
            PreviewReverseAsync,
            CanPreviewReverse,
            HandleReversePreviewFailure);
    }

    public event EventHandler<AudioFolderTransformationReversePreviewRequestedEventArgs>? ReversePreviewRequested;

    public AudioFolderTransformationPlan Plan { get; }

    public string Title { get; }

    public string Summary
    {
        get => summary;
        private set => SetProperty(ref summary, value);
    }

    public IReadOnlyCollection<AudioFolderTransformationPreviewEntryViewModel> Entries { get; }

    public AsyncRelayCommand PerformRenameCommand { get; }

    public AsyncRelayCommand PreviewReverseCommand { get; }

    public bool IsExecuting
    {
        get => isExecuting;
        private set
        {
            if (SetProperty(ref isExecuting, value))
            {
                RefreshCommands();
            }
        }
    }

    public AudioFolderTransformationPreviewEntryViewModel? SelectedEntry
    {
        get => selectedEntry;
        set
        {
            if (SetProperty(ref selectedEntry, value))
            {
                RefreshAffectedFiles();
                OnPropertyChanged(nameof(AffectedFilesHeading));
            }
        }
    }

    public IReadOnlyCollection<AudioFolderTransformationAffectedFileGroupViewModel> AffectedFileGroups
    {
        get => affectedFileGroups;
        private set => SetProperty(ref affectedFileGroups, value);
    }

    public string AffectedFilesHeading
    {
        get
        {
            var count = AffectedFileGroups.Sum(group => group.FilePaths.Count);
            return SelectedEntry is null
                ? $"Affected physical files — all folders ({count})"
                : $"Affected physical files — Disc ID {SelectedEntry.DiscIdentity} ({count})";
        }
    }

    private bool CanPerformRename() => executeAsync is not null
        && !IsExecuting
        && !executionBlocked
        && executionResult is null
        && Entries.Any(entry => entry.IsReady);

    private async Task PerformRenameAsync()
    {
        if (executeAsync is null)
        {
            return;
        }

        var readyIds = Entries
            .Where(entry => entry.IsReady)
            .Select(entry => entry.EntryId)
            .ToArray();
        if (readyIds.Length == 0)
        {
            return;
        }

        IsExecuting = true;
        try
        {
            var result = await executeAsync(readyIds);
            if (result is null)
            {
                return;
            }

            executionResult = result;
            var resultsById = result.Entries.ToDictionary(entry => entry.EntryId, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in Entries)
            {
                if (resultsById.TryGetValue(entry.EntryId, out var entryResult))
                {
                    entry.SetExecutionResult(entryResult);
                }

            }

            Summary = result.SnapshotWarning is null
                ? result.Summary
                : $"{result.Summary}. {result.SnapshotWarning}";
        }
        finally
        {
            IsExecuting = false;
            RefreshCommands();
        }
    }

    private bool CanPreviewReverse() => !IsExecuting
        && createReversePreviewAsync is not null
        && executionResult?.CanReverse == true;

    private async Task PreviewReverseAsync()
    {
        if (createReversePreviewAsync is null || executionResult?.CanReverse != true)
        {
            return;
        }

        IsExecuting = true;
        try
        {
            var preview = await createReversePreviewAsync(executionResult.OperationId);
            ReversePreviewRequested?.Invoke(
                this,
                new AudioFolderTransformationReversePreviewRequestedEventArgs(preview));
        }
        finally
        {
            IsExecuting = false;
        }
    }

    private void HandleExecutionFailure(Exception exception)
    {
        executionBlocked = true;
        Summary = $"Folder rename stopped: {exception.Message} Restart Cadenza to recover any journaled in-progress operation before trying another rename.";
        RefreshCommands();
    }

    private void HandleReversePreviewFailure(Exception exception)
    {
        Summary = $"Could not prepare reverse preview: {exception.Message}";
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        PerformRenameCommand.RaiseCanExecuteChanged();
        PreviewReverseCommand.RaiseCanExecuteChanged();
    }

    private void RefreshAffectedFiles()
    {
        IEnumerable<AudioFolderTransformationPreviewEntryViewModel> entries = SelectedEntry is null
            ? Entries
            : [SelectedEntry];
        AffectedFileGroups = entries
            .Select(entry => new AudioFolderTransformationAffectedFileGroupViewModel(
                $"Disc ID {entry.DiscIdentity}: {entry.SourcePath}",
                entry.PhysicalFilePaths))
            .ToArray();
    }
}

// Groups affected file paths under the concrete folder heading shown in the rename review.
public sealed record AudioFolderTransformationAffectedFileGroupViewModel(
    string FolderLabel,
    IReadOnlyCollection<string> FilePaths);

// Presents the proposed paths, checks, and execution outcome for one stable rename entry.
public sealed class AudioFolderTransformationPreviewEntryViewModel : ObservableObject
{
    private string executionStatus = "Not yet performed";

    // Formats the planned entry's checks and paths for the preview dialog.
    public AudioFolderTransformationPreviewEntryViewModel(AudioFolderTransformationPlanEntry entry, AudioTierLabels tierLabels)
    {
        Entry = entry;
        Status = entry.IsAccepted ? "Ready" : "Blocked";
        DiscIdentity = entry.ObservedDiscIndex > 0
            ? entry.ObservedDiscIndex.ToString("D4") + entry.Identity?.SegmentSuffix
            : string.Empty;
        RootRole = tierLabels.For(entry.RootRole);
        Warnings = entry.Warnings.Count == 0 ? "none" : string.Join(Environment.NewLine, entry.Warnings);
        RejectionReasons = entry.IsAccepted ? "none" : string.Join(Environment.NewLine, entry.RejectionReasons);
        PathLengths = $"Folder component {entry.SourceComponentLength} → {entry.TargetComponentLength}; "
            + $"longest path {entry.LongestSourcePathLength} → {entry.LongestTargetPathLength}";
    }

    public AudioFolderTransformationPlanEntry Entry { get; }

    public string Status { get; }

    public bool IsReady => Entry.IsAccepted;

    public string ExecutionStatus
    {
        get => executionStatus;
        private set => SetProperty(ref executionStatus, value);
    }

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

    public string SafetyResultHeading => IsReady ? "Ready to rename" : "Blocked because";

    public string SafetyResultDetail => IsReady
        ? "All planning checks passed."
        : RejectionReasons;

    public string PathLengths { get; }

    public string InventoryFingerprint => Entry.InventoryFingerprint;

    // Applies the latest execution outcome without replacing the planned source and target information.
    public void SetExecutionResult(AudioFolderTransformationExecutionEntryResult result)
    {
        ExecutionStatus = $"{result.State}: {result.Message}";
    }
}

// Carries the immutable preview workflow to the WPF host that opens its window.
public sealed class AudioFolderTransformationPreviewRequestedEventArgs : EventArgs
{
    public AudioFolderTransformationPreviewRequestedEventArgs(
        AudioFolderTransformationPreviewViewModel preview)
    {
        Preview = preview;
    }

    public AudioFolderTransformationPreviewViewModel Preview { get; }
}

// Carries the separately reviewed reverse plan to the WPF preview host.
public sealed class AudioFolderTransformationReversePreviewRequestedEventArgs : EventArgs
{
    public AudioFolderTransformationReversePreviewRequestedEventArgs(
        AudioFolderTransformationPreviewViewModel preview)
    {
        Preview = preview;
    }

    public AudioFolderTransformationPreviewViewModel Preview { get; }
}
