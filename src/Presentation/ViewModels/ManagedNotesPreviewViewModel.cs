using Cadenza.Application.Filesystem;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Shows generated note content for review and reports the outcome of approved folder writes.
public sealed class ManagedNotesPreviewViewModel : ObservableObject
{
    private readonly Func<IReadOnlyCollection<string>, Task<ManagedNotesWriteBatchResult>> executeAsync;
    private ManagedNotesPreviewEntryViewModel? selectedEntry;
    private string summary;
    private bool isExecuting;
    private bool hasExecuted;

    // Builds display rows from the reviewed plan and connects the explicit write action.
    public ManagedNotesPreviewViewModel(
        ManagedNotesPlan plan,
        Func<IReadOnlyCollection<string>, Task<ManagedNotesWriteBatchResult>> executeAsync)
    {
        Plan = plan;
        this.executeAsync = executeAsync;
        Entries = plan.Entries.Select(entry => new ManagedNotesPreviewEntryViewModel(entry)).ToArray();
        selectedEntry = Entries.FirstOrDefault();
        summary = $"{plan.ReadyCount} ready, {plan.BlockedCount} blocked; no files changed";
        PerformWriteCommand = new AsyncRelayCommand(PerformWriteAsync, CanPerformWrite, HandleFailure);
    }

    public ManagedNotesPlan Plan { get; }

    public IReadOnlyCollection<ManagedNotesPreviewEntryViewModel> Entries { get; }

    public AsyncRelayCommand PerformWriteCommand { get; }

    public ManagedNotesPreviewEntryViewModel? SelectedEntry
    {
        get => selectedEntry;
        set
        {
            if (SetProperty(ref selectedEntry, value))
            {
                OnPropertyChanged(nameof(SelectedContent));
                OnPropertyChanged(nameof(SelectedDetails));
            }
        }
    }

    public string SelectedContent => SelectedEntry?.Content ?? string.Empty;

    public string SelectedDetails => SelectedEntry is null
        ? "Select a target to inspect its complete output and safety state."
        : SelectedEntry.Details;

    public string Summary
    {
        get => summary;
        private set => SetProperty(ref summary, value);
    }

    public bool IsExecuting
    {
        get => isExecuting;
        private set
        {
            if (SetProperty(ref isExecuting, value))
            {
                PerformWriteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private bool CanPerformWrite() => !IsExecuting && !hasExecuted && Entries.Any(entry => entry.IsReady);

    private async Task PerformWriteAsync()
    {
        IsExecuting = true;
        try
        {
            var readyIds = Entries.Where(entry => entry.IsReady).Select(entry => entry.EntryId).ToArray();
            var result = await executeAsync(readyIds);
            var byId = result.Entries.ToDictionary(entry => entry.EntryId, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in Entries)
            {
                if (byId.TryGetValue(entry.EntryId, out var entryResult))
                {
                    entry.Apply(entryResult);
                }
            }

            hasExecuted = true;
            Summary = result.Summary;
            OnPropertyChanged(nameof(SelectedDetails));
        }
        finally
        {
            IsExecuting = false;
            PerformWriteCommand.RaiseCanExecuteChanged();
        }
    }

    private void HandleFailure(Exception exception)
    {
        hasExecuted = true;
        Summary = $"Notes write stopped: {exception.Message}";
        PerformWriteCommand.RaiseCanExecuteChanged();
    }
}

// Presents one planned note destination, its proposed content, and its verified write outcome.
public sealed class ManagedNotesPreviewEntryViewModel : ObservableObject
{
    private string executionStatus = "Not yet performed";

    public ManagedNotesPreviewEntryViewModel(ManagedNotesPlanEntry entry)
    {
        Entry = entry;
    }

    public ManagedNotesPlanEntry Entry { get; }
    public string EntryId => Entry.EntryId;
    public string DiscIdentity => Entry.DiscIndex.ToString("D4");
    public string DiscTitle => Entry.DiscTitle;
    public string TargetPath => Entry.TargetPath;
    public string Action => Entry.Disposition.ToString();
    public string Content => Entry.Content;
    public bool IsReady => Entry.IsReady;
    public string ExecutionStatus
    {
        get => executionStatus;
        private set => SetProperty(ref executionStatus, value);
    }

    public string Details => Entry.IsReady
        ? $"Ready to {Action.ToLowerInvariant()}. Existing managed content is revalidated immediately before atomic publication.\nExecution: {ExecutionStatus}"
        : $"Blocked because: {Entry.BlockedReason}";

    // Updates the selected notes entry with its reported execution result.
    public void Apply(ManagedNotesWriteEntryResult result)
    {
        ExecutionStatus = $"{result.State}: {result.Message}";
        OnPropertyChanged(nameof(Details));
    }
}

// Carries a managed-notes preview to the WPF host that presents it for approval.
public sealed class ManagedNotesPreviewRequestedEventArgs : EventArgs
{
    public ManagedNotesPreviewRequestedEventArgs(ManagedNotesPreviewViewModel preview)
    {
        Preview = preview;
    }

    public ManagedNotesPreviewViewModel Preview { get; }
}
