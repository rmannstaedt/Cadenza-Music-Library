using System.ComponentModel;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.Commands;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class AudioFolderTransformationPreviewViewModel : ObservableObject
{
    private readonly Func<IReadOnlyCollection<string>, Task<AudioFolderTransformationExecutionResult?>>? executeAsync;
    private readonly Func<Guid, Task<AudioFolderTransformationPreviewViewModel>>? createReversePreviewAsync;
    private AudioFolderTransformationPreviewEntryViewModel? selectedEntry;
    private AudioFolderTransformationExecutionResult? executionResult;
    private string summary;
    private bool isExecuting;
    private bool executionBlocked;

    public AudioFolderTransformationPreviewViewModel(
        AudioFolderTransformationPlan plan,
        Func<IReadOnlyCollection<string>, Task<AudioFolderTransformationExecutionResult?>>? executeAsync = null,
        Func<Guid, Task<AudioFolderTransformationPreviewViewModel>>? createReversePreviewAsync = null)
    {
        Plan = plan;
        this.executeAsync = executeAsync;
        this.createReversePreviewAsync = createReversePreviewAsync;
        Entries = plan.Entries
            .Select(entry => new AudioFolderTransformationPreviewEntryViewModel(entry))
            .ToArray();
        foreach (var entry in Entries)
        {
            entry.PropertyChanged += OnEntryPropertyChanged;
        }

        selectedEntry = Entries.FirstOrDefault();
        Title = plan.Target == AudioFolderTransformationTarget.TrailingHash
            ? "Preview conversion to #dddd format"
            : "Preview conversion to leading dddd format";
        summary = $"{plan.AcceptedCount} accepted, {plan.RejectedCount} rejected — check each accepted folder you explicitly approve";
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, CanApply, HandleExecutionFailure);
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

    public AsyncRelayCommand ApplyCommand { get; }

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
        set => SetProperty(ref selectedEntry, value);
    }

    private bool CanApply() => executeAsync is not null
        && !IsExecuting
        && !executionBlocked
        && executionResult is null
        && Entries.Any(entry => entry.IsApproved);

    private async Task ApplyAsync()
    {
        if (executeAsync is null)
        {
            return;
        }

        var approvedIds = Entries
            .Where(entry => entry.IsApproved)
            .Select(entry => entry.EntryId)
            .ToArray();
        if (approvedIds.Length == 0)
        {
            return;
        }

        IsExecuting = true;
        try
        {
            var result = await executeAsync(approvedIds);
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

                entry.LockApproval();
            }

            Summary = result.Summary;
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

    private void OnEntryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AudioFolderTransformationPreviewEntryViewModel.IsApproved))
        {
            ApplyCommand.RaiseCanExecuteChanged();
        }
    }

    private void HandleExecutionFailure(Exception exception)
    {
        executionBlocked = true;
        foreach (var entry in Entries)
        {
            entry.LockApproval();
        }

        Summary = $"Folder rename stopped: {exception.Message} Restart Music Library to recover any journaled in-progress operation before trying another rename.";
        RefreshCommands();
    }

    private void HandleReversePreviewFailure(Exception exception)
    {
        Summary = $"Could not prepare reverse preview: {exception.Message}";
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        ApplyCommand.RaiseCanExecuteChanged();
        PreviewReverseCommand.RaiseCanExecuteChanged();
    }
}

public sealed class AudioFolderTransformationPreviewEntryViewModel : ObservableObject
{
    private bool isApproved;
    private bool approvalLocked;
    private string executionStatus = "Not executed";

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

    public bool CanApprove => Entry.IsAccepted && !approvalLocked;

    public bool IsApproved
    {
        get => isApproved;
        set
        {
            if (CanApprove)
            {
                SetProperty(ref isApproved, value);
            }
        }
    }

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

    public string PathLengths { get; }

    public string InventoryFingerprint => Entry.InventoryFingerprint;

    public void SetExecutionResult(AudioFolderTransformationExecutionEntryResult result)
    {
        ExecutionStatus = $"{result.State}: {result.Message}";
    }

    public void LockApproval()
    {
        if (approvalLocked)
        {
            return;
        }

        approvalLocked = true;
        OnPropertyChanged(nameof(CanApprove));
    }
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

public sealed class AudioFolderTransformationReversePreviewRequestedEventArgs : EventArgs
{
    public AudioFolderTransformationReversePreviewRequestedEventArgs(
        AudioFolderTransformationPreviewViewModel preview)
    {
        Preview = preview;
    }

    public AudioFolderTransformationPreviewViewModel Preview { get; }
}
