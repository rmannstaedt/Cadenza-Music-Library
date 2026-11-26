using Cadenza.Application.Models;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Keeps the catalog-wide name draft and its approval independent of the single-genre editor.
public sealed class TierNamesViewModel : ObservableObject
{
    private readonly AudioTierLabels saved;
    private readonly Func<AudioTierLabels, AudioTierLabels, Task<GenreCatalogSnapshot>> apply;
    private AudioTierLabels? reviewed;
    private string curated;
    private string staging;
    private string secondary;
    private string? error;
    private bool isBusy;

    public TierNamesViewModel(AudioTierLabels saved, Func<AudioTierLabels, AudioTierLabels, Task<GenreCatalogSnapshot>> apply)
    {
        this.saved = saved;
        this.apply = apply;
        curated = saved.Curated;
        staging = saved.Staging;
        secondary = saved.Secondary;
        ReviewCommand = new RelayCommand(Review, () => IsEditing);
        EditAgainCommand = new RelayCommand(() => SetReview(null), () => IsReviewing && !IsBusy);
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, () => IsReviewing && !IsBusy);
    }

    public event EventHandler? Committed;
    public GenreCatalogSnapshot? CommittedCatalog { get; private set; }
    public string Curated { get => curated; set => SetProperty(ref curated, value); }
    public string Staging { get => staging; set => SetProperty(ref staging, value); }
    public string Secondary { get => secondary; set => SetProperty(ref secondary, value); }
    public string? Error { get => error; private set => SetProperty(ref error, value); }
    public bool IsReviewing => reviewed is not null;
    public bool IsEditing => !IsReviewing;
    public bool CanClose => !IsBusy;
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanClose));
                RefreshCommands();
            }
        }
    }
    public IReadOnlyList<TierNameChange> ReviewRows { get; private set; } = [];
    public RelayCommand ReviewCommand { get; }
    public RelayCommand EditAgainCommand { get; }
    public AsyncRelayCommand ApplyCommand { get; }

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
        RefreshCommands();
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
            CommittedCatalog = await apply(saved, approved);
        }
        catch (Exception exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
        if (CommittedCatalog is not null)
        {
            Committed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RefreshCommands()
    {
        ReviewCommand.RaiseCanExecuteChanged();
        EditAgainCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();
    }
}

// Shows the exact catalog-wide label change the owner is approving.
public sealed record TierNameChange(string Saved, string Proposed);
