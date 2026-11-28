using Cadenza.Application.Models;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Keeps the catalog-wide name draft and its approval independent of the single-genre editor.
public sealed class TierNamesViewModel : ObservableObject
{
    private AudioTierLabels saved;
    private readonly Func<AudioTierLabels, AudioTierLabels, Task> apply;
    private AudioTierLabels? reviewed;
    private string curated;
    private string staging;
    private string secondary;
    private string? error;
    private bool isBusy;

    public TierNamesViewModel(AudioTierLabels saved, Func<AudioTierLabels, AudioTierLabels, Task> apply)
    {
        this.saved = saved;
        this.apply = apply;
        curated = saved.Curated;
        staging = saved.Staging;
        secondary = saved.Secondary;
        ReviewCommand = new RelayCommand(Review, () => IsEditing && HasChanges && !IsBusy);
        EditAgainCommand = new RelayCommand(() => SetReview(null), () => IsReviewing && !IsBusy);
        DiscardCommand = new RelayCommand(() => LoadSaved(saved), () => HasChanges && !IsBusy);
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, () => IsReviewing && !IsBusy);
    }

    public string Curated { get => curated; set => SetName(ref curated, value, nameof(Curated)); }
    public string Staging { get => staging; set => SetName(ref staging, value, nameof(Staging)); }
    public string Secondary { get => secondary; set => SetName(ref secondary, value, nameof(Secondary)); }
    public string? Error { get => error; private set => SetProperty(ref error, value); }
    public bool IsReviewing => reviewed is not null;
    public bool IsEditing => !IsReviewing;
    public bool HasChanges => IsReviewing || Curated != saved.Curated || Staging != saved.Staging || Secondary != saved.Secondary;
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                RefreshCommands();
            }
        }
    }
    public IReadOnlyList<TierNameChange> ReviewRows { get; private set; } = [];
    public RelayCommand ReviewCommand { get; }
    public RelayCommand EditAgainCommand { get; }
    public RelayCommand DiscardCommand { get; }
    public AsyncRelayCommand ApplyCommand { get; }

    // Rebases later reviews on the names confirmed by the catalog.
    internal void LoadSaved(AudioTierLabels labels)
    {
        saved = labels;
        Curated = labels.Curated;
        Staging = labels.Staging;
        Secondary = labels.Secondary;
        SetReview(null);
    }

    private void SetName(ref string field, string value, string property)
    {
        if (SetProperty(ref field, value, property))
        {
            Error = null;
            NotifyDraft();
        }
    }

    private void Review()
    {
        try
        {
            var proposal = new AudioTierLabels(Curated, Staging, Secondary).Validate();
            if (proposal == saved)
            {
                Error = "Enter a different name to review a change.";
                return;
            }
            SetReview(proposal);
        }
        catch (InvalidOperationException exception)
        {
            Error = exception.Message;
        }
    }

    private void SetReview(AudioTierLabels? proposal)
    {
        reviewed = proposal;
        Error = null;
        ReviewRows = proposal is null ? [] : AudioTierLabels.Roles
            .Select(role => new TierNameChange(saved.For(role), proposal.For(role)))
            .Where(change => change.Saved != change.Proposed).ToArray();
        OnPropertyChanged(nameof(ReviewRows));
        OnPropertyChanged(nameof(IsReviewing));
        OnPropertyChanged(nameof(IsEditing));
        NotifyDraft();
    }

    private async Task ApplyAsync()
    {
        if (reviewed is not { } approved)
        {
            return;
        }
        IsBusy = true;
        Error = null;
        try
        {
            await apply(saved, approved);
        }
        catch (Exception exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void NotifyDraft()
    {
        OnPropertyChanged(nameof(HasChanges));
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        ReviewCommand.RaiseCanExecuteChanged();
        EditAgainCommand.RaiseCanExecuteChanged();
        DiscardCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();
    }
}

// Shows the exact catalog-wide label change the owner is approving.
public sealed record TierNameChange(string Saved, string Proposed);
