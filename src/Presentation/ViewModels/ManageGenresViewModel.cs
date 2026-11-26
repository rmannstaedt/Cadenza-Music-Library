using System.Collections.ObjectModel;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Holds a single genre draft and exposes the reviewed request until the owner applies or discards it.
public sealed class ManageGenresViewModel : ObservableObject
{
    private readonly GenreCatalogSnapshot catalog;
    private readonly IReadOnlyList<AudioStorageBinding> bindings;
    private readonly Func<GenreChangeRequest, Task<GenreChangePreview>> prepare;
    private readonly Func<GenreChangePreview, Task<GenreCatalogSnapshot>> apply;
    private GenreDefinition? selectedGenre;
    private GenreDefinition? draft;
    private GenreChangePreview? review;
    private bool retireDraft;
    private bool editingWithoutGenre;
    private string name = string.Empty;
    private GenreType type;
    private GenreCreditPolicy creditPolicy;
    private GenreDeleteDestination? deleteDestination;
    private bool isBusy;
    private string? error;
    private string? configurationStatus;

    public ManageGenresViewModel(
        GenreCatalogSnapshot catalog,
        IReadOnlyList<AudioStorageBinding> bindings,
        Func<GenreChangeRequest, Task<GenreChangePreview>> prepare,
        Func<GenreChangePreview, Task<GenreCatalogSnapshot>> apply)
    {
        this.catalog = catalog;
        this.bindings = bindings;
        this.prepare = prepare;
        this.apply = apply;
        Genres = catalog.NavigationLayout.Where(entry => entry.GenreKey is not null)
            .Select(entry => catalog.FindActive(new TrackGenre(entry.GenreKey!))!).ToArray();
        selectedGenre = Genres.FirstOrDefault();
        AddCommand = new RelayCommand(StartNew, () => IsBrowsing);
        EditCommand = new RelayCommand(() => BeginDraft(SelectedGenre!, retire: false), () => IsBrowsing && SelectedGenre is not null);
        DeleteCommand = new RelayCommand(() => BeginDraft(SelectedGenre!, retire: true), () => IsBrowsing && SelectedGenre is not null);
        EditSourcesWithoutGenreCommand = new RelayCommand(() => BeginDraft(null, retire: false), () => IsBrowsing);
        AddSourceCommand = new RelayCommand(() => AddSource(string.Empty, AudioStorageRootRole.Curated), () => IsEditing && !IsBusy);
        CancelDraftCommand = new RelayCommand(CancelDraft, () => HasDraft && !IsBusy);
        BackCommand = new RelayCommand(ReturnToDraft, () => IsReviewing && !IsBusy);
        ReviewCommand = new AsyncRelayCommand(ReviewAsync, () => !IsBusy && (IsEditing || IsDeleting && DeleteDestination is not null));
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, () => IsReviewing && !IsBusy);
    }

    public IReadOnlyList<GenreDefinition> Genres { get; }
    public GenreCatalogSnapshot Catalog => catalog;
    public AudioTierLabels TierLabels => catalog.TierLabels;
    public IReadOnlyList<GenreTierOption> TierOptions => AudioTierLabels.Roles
        .Select(role => new GenreTierOption(role, TierLabels.For(role))).ToArray();
    public ObservableCollection<GenreSourceEditorRow> SourceRows { get; } = [];
    public IReadOnlyList<GenreDeleteDestination> DeleteDestinations { get; private set; } = [];
    public GenreCatalogSnapshot? CommittedCatalog { get; private set; }
    public event EventHandler? ChangeCommitted;
    public RelayCommand AddCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand EditSourcesWithoutGenreCommand { get; }
    public RelayCommand AddSourceCommand { get; }
    public RelayCommand CancelDraftCommand { get; }
    public RelayCommand BackCommand { get; }
    public AsyncRelayCommand ReviewCommand { get; }
    public AsyncRelayCommand ApplyCommand { get; }

    public GenreDefinition? SelectedGenre
    {
        get => selectedGenre;
        set
        {
            if (SetProperty(ref selectedGenre, value))
            {
                OnPropertyChanged(nameof(SavedDetails));
                OnPropertyChanged(nameof(SavedSourceRows));
                OnPropertyChanged(nameof(HasSavedSources));
                OnPropertyChanged(nameof(ShowNoSavedSources));
                OnPropertyChanged(nameof(InactiveSourceHistory));
                OnPropertyChanged(nameof(HasInactiveSourceHistory));
                EditCommand.RaiseCanExecuteChanged();
                DeleteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string Name { get => name; set => SetProperty(ref name, value); }
    public GenreType Type { get => type; set => SetProperty(ref type, value); }
    public GenreCreditPolicy CreditPolicy { get => creditPolicy; set => SetProperty(ref creditPolicy, value); }
    public GenreDeleteDestination? DeleteDestination
    {
        get => deleteDestination;
        set
        {
            if (SetProperty(ref deleteDestination, value))
            {
                ReviewCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsBrowsing => !HasDraft;
    public bool IsEditing => HasDraft && review is null && !retireDraft;
    public bool IsEditingGenre => IsEditing && !editingWithoutGenre;
    public bool IsDeleting => draft is not null && review is null && retireDraft;
    public bool IsReviewing => review is not null;
    public bool HasDraft => draft is not null || editingWithoutGenre;
    public bool IsPreparingChange => IsEditing || IsDeleting;
    public string DraftTitle => editingWithoutGenre ? "Folders without a genre"
        : retireDraft ? $"Delete {draft?.Name}"
        : draft?.Key == SelectedGenre?.Key ? $"Edit {draft?.Name}" : "Add genre";
    public string ApplyLabel => retireDraft ? "Delete genre" : "Apply changes";
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanInteract));
                NotifyCommands();
            }
        }
    }
    public bool CanInteract => !IsBusy;
    public string? Error { get => error; private set => SetProperty(ref error, value); }
    public string? ConfigurationStatus { get => configurationStatus; private set => SetProperty(ref configurationStatus, value); }
    public IReadOnlyList<string> ReviewDetails { get; private set; } = [];

    public string SavedDetails
    {
        get
        {
            if (SelectedGenre is not { } genre)
            {
                return "Add a genre to configure its views and source folders.";
            }

            return $"{genre.Type} genre{Environment.NewLine}{DescribePolicy(genre.CreditPolicy)}";
        }
    }

    public IReadOnlyList<GenreSourceSummaryRow> SavedSourceRows => SelectedGenre is { } selected
        ? bindings.Where(binding => binding.IsEnabled && binding.Root.GenreKey == selected.Key)
            .Select(binding => new GenreSourceSummaryRow(TierLabels.For(binding.Root.Role),
                binding.Root.RootPath, binding.Root.IsUnavailable)).ToArray()
        : [];

    public bool HasSavedSources => SavedSourceRows.Count > 0;
    public bool ShowNoSavedSources => SelectedGenre is not null && !HasSavedSources;

    public string InactiveSourceHistory => string.Join(Environment.NewLine, bindings
        .Where(binding => !binding.IsEnabled && binding.Root.GenreKey == SelectedGenre?.Key && SelectedGenre is not null)
        .Select(binding => DescribeSource(binding.Root)));
    public bool HasInactiveSourceHistory => InactiveSourceHistory.Length > 0;

    public string InactiveSourcesWithoutGenre => string.Join(Environment.NewLine, bindings
        .Where(binding => !binding.IsEnabled && binding.Root.GenreKey is null)
        .Select(binding => DescribeSource(binding.Root)));
    public bool HasInactiveSourcesWithoutGenre => editingWithoutGenre && InactiveSourcesWithoutGenre.Length > 0;

    private void StartNew() => BeginDraft(new GenreDefinition(new TrackGenre($"user-{Guid.NewGuid():N}"),
        string.Empty, GenreType.Disc, GenreCreditPolicy.RequireComposerOrPerformer), retire: false);

    private void BeginDraft(GenreDefinition? definition, bool retire)
    {
        draft = definition;
        retireDraft = retire;
        editingWithoutGenre = definition is null;
        Name = definition?.Name ?? string.Empty;
        Type = definition?.Type ?? GenreType.Disc;
        CreditPolicy = definition?.CreditPolicy ?? GenreCreditPolicy.RequireComposerOrPerformer;
        DeleteDestination = null;
        DeleteDestinations = retire
            ? new[] { new GenreDeleteDestination(TrackGenre.Unassigned, "Leave tracks Unassigned") }
                .Concat(Genres.Where(genre => genre.Key != definition?.Key)
                    .Select(genre => new GenreDeleteDestination(genre.Key, $"Reassign to {genre.Name}"))).ToArray()
            : [];
        OnPropertyChanged(nameof(DeleteDestinations));
        SourceRows.Clear();
        if (!retire)
        {
            foreach (var binding in bindings.Where(binding => binding.IsEnabled && binding.Root.GenreKey == definition?.Key))
            {
                AddSource(binding.Root.RootPath, binding.Root.Role, binding.Root.IsUnavailable);
            }
        }
        Error = null;
        NotifyStage();
    }

    private void AddSource(string path, AudioStorageRootRole tier, bool unavailable = false) =>
        SourceRows.Add(new GenreSourceEditorRow(path, tier, unavailable, row => SourceRows.Remove(row)));

    private void CancelDraft()
    {
        draft = null;
        editingWithoutGenre = false;
        retireDraft = false;
        SourceRows.Clear();
        ReturnToDraft();
    }

    private void ReturnToDraft()
    {
        review = null;
        Error = null;
        NotifyStage();
    }

    // Builds a typed request from editable inputs and displays consequences only after preparation succeeds.
    private async Task ReviewAsync()
    {
        if (!HasDraft)
        {
            return;
        }

        IsBusy = true;
        Error = null;
        try
        {
            var definition = draft;
            var request = retireDraft && definition is not null
                ? new GenreChangeRequest(definition with { IsRetired = true }, DeleteDestination?.Key)
                : new GenreChangeRequest(definition is null ? null : definition with { Name = Name, Type = Type, CreditPolicy = CreditPolicy },
                    Sources: SourceRows.Select(row => new GenreSourceDraft(row.Path, row.Tier)).ToArray());
            var prepared = await prepare(request);
            ReviewDetails = DescribeReview(prepared).ToArray();
            OnPropertyChanged(nameof(ReviewDetails));
            review = prepared;
            NotifyStage();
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

    // Keeps the reviewed request available on a failed or unconfirmed apply.
    private async Task ApplyAsync()
    {
        if (review is null)
        {
            return;
        }

        IsBusy = true;
        Error = null;
        try
        {
            CommittedCatalog = await apply(review);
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
            ChangeCommitted?.Invoke(this, EventArgs.Empty);
        }
    }

    // Returns a committed configuration from a child editor through the same window result.
    public void CompleteConfigurationChange(GenreCatalogSnapshot committed)
    {
        CommittedCatalog = committed;
        ChangeCommitted?.Invoke(this, EventArgs.Empty);
    }

    // Keeps file exchanges and their errors in the manager while it waits for the dialog or SQL.
    public async Task RunConfigurationActionAsync(
        Func<Task<(GenreCatalogSnapshot? Committed, string? Status)>> action)
    {
        if (IsBusy)
        {
            return;
        }
        IsBusy = true;
        Error = null;
        ConfigurationStatus = null;
        (GenreCatalogSnapshot? Committed, string? Status) result = default;
        try
        {
            result = await action();
            ConfigurationStatus = result.Status;
        }
        catch (Exception exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
        if (result.Committed is { } saved)
        {
            CompleteConfigurationChange(saved);
        }
    }


    private IEnumerable<string> DescribeReview(GenreChangePreview preview)
    {
        var definition = preview.Request.Definition;
        if (definition is null)
        {
            yield return "Save folders without a genre.";
        }
        else if (definition.IsRetired)
        {
            var destination = preview.Request.ReassignTo == TrackGenre.Unassigned ? "Unassigned"
                : catalog.Display(preview.Request.ReassignTo!.Value);
            var tracks = preview.TrackCount == 1 ? "1 track" : $"{preview.TrackCount} tracks";
            var discs = preview.DiscCount == 1 ? "1 disc" : $"{preview.DiscCount} discs";
            yield return $"Delete '{definition.Name}' and assign {tracks} across {discs} to '{destination}'.";
        }
        else
        {
            var added = catalog.Find(definition.Key) is null;
            yield return $"{(added ? "Add" : "Save")} '{definition.Name}' as a {definition.Type} genre.";
            yield return DescribePolicy(definition.CreditPolicy);
        }
        if (preview.CreditIssueCount == 1)
        {
            yield return "1 track will need a composer or performer.";
        }
        else if (preview.CreditIssueCount > 1)
        {
            yield return $"{preview.CreditIssueCount} tracks will need a composer or performer.";
        }
        foreach (var source in definition is { IsRetired: true } ? preview.CurrentSources : preview.ReleasedSources)
        {
            var owner = source.GenreKey is { } genre ? $" for '{catalog.Display(genre)}'" : string.Empty;
            yield return $"Deactivate {DescribeSource(source)}{owner}. Its observations are kept in history.";
        }
        foreach (var source in preview.AddedSources)
        {
            var unavailable = preview.SourceAvailability?.UnavailablePaths.Contains(source.Path) == true;
            var tier = TierLabels.For(source.Tier);
            yield return $"Add {tier} folder '{source.Path}'." + (unavailable ? " This folder is currently unavailable." : "");
        }
        foreach (var source in preview.OverlappingSources)
        {
            yield return $"Nested source at '{source.RootPath}'. Each file will use the most specific source folder.";
        }
        foreach (var source in preview.NestedAddedSources)
        {
            yield return $"'{source.Path}' is nested inside another added folder. It will own its own subtree.";
        }
    }

    private static string DescribePolicy(GenreCreditPolicy rule) => rule == GenreCreditPolicy.AllowBlank
        ? "Composer and performer may both be blank." : "Each track requires a composer or performer.";

    private string DescribeSource(AudioStorageRoot source) => $"{TierLabels.For(source.Role)} '{source.RootPath}'";

    private void NotifyStage()
    {
        OnPropertyChanged(nameof(IsBrowsing));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsEditingGenre));
        OnPropertyChanged(nameof(IsDeleting));
        OnPropertyChanged(nameof(IsReviewing));
        OnPropertyChanged(nameof(HasDraft));
        OnPropertyChanged(nameof(IsPreparingChange));
        OnPropertyChanged(nameof(DraftTitle));
        OnPropertyChanged(nameof(ApplyLabel));
        OnPropertyChanged(nameof(HasInactiveSourcesWithoutGenre));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        AddCommand.RaiseCanExecuteChanged();
        EditCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
        EditSourcesWithoutGenreCommand.RaiseCanExecuteChanged();
        AddSourceCommand.RaiseCanExecuteChanged();
        CancelDraftCommand.RaiseCanExecuteChanged();
        BackCommand.RaiseCanExecuteChanged();
        ReviewCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();
    }
}

// Keeps the ComboBox label separate from the tier identity stored with a source.
public sealed record GenreTierOption(AudioStorageRootRole Role, string Label);

// Identifies the exact destination chosen for a deleted genre's tracks.
public sealed record GenreDeleteDestination(TrackGenre Key, string Label);

// Separates the active source's tier, folder and availability for the saved overview.
public sealed record GenreSourceSummaryRow(string Tier, string Folder, bool IsUnavailable);

// Allows a source path and tier to be edited without updating the saved binding.
public sealed class GenreSourceEditorRow : ObservableObject
{
    private readonly string savedPath;
    private readonly bool unavailable;
    private string path;
    private AudioStorageRootRole tier;

    public GenreSourceEditorRow(string path, AudioStorageRootRole tier, bool unavailable, Action<GenreSourceEditorRow> remove)
    {
        this.path = savedPath = path;
        this.tier = tier;
        this.unavailable = unavailable;
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public string Path
    {
        get => path;
        set
        {
            if (SetProperty(ref path, value))
            {
                OnPropertyChanged(nameof(IsUnavailable));
            }
        }
    }
    public AudioStorageRootRole Tier { get => tier; set => SetProperty(ref tier, value); }
    public bool IsUnavailable => unavailable && string.Equals(path, savedPath, StringComparison.OrdinalIgnoreCase);
    public RelayCommand RemoveCommand { get; }
}
