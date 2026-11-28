using System.Collections.ObjectModel;
using System.ComponentModel;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.Commands;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Keeps the saved configuration and a single reviewed draft available throughout the management session.
public sealed class ManageGenresViewModel : ObservableObject
{
    private const string FoldersWithoutGenre = "Folders without a genre";
    private GenreConfigurationInventory inventory;
    private readonly Func<GenreChangeRequest, Task<GenreChangePreview>> prepare;
    private readonly Func<GenreChangePreview, Task<GenreCatalogSnapshot>> apply;
    private readonly Func<Task<GenreConfigurationInventory>> loadSavedConfiguration;
    private GenreManagementTab selectedTab = GenreManagementTab.Genres;
    private GenreNavigationEntry? selectionAfterReload;
    private GenreDefinition? draft;
    private GenreChangePreview? review;
    private bool retireDraft;
    private IReadOnlyList<GenreSourceDraft> savedUngenredSources = [];
    private string name = string.Empty;
    private GenreType type;
    private GenreCreditPolicy creditPolicy;
    private GenreDeleteDestination? deleteDestination;
    private bool isBusy;
    private bool needsRefresh;
    private string? error;
    private string? configurationStatus;

    public ManageGenresViewModel(
        GenreConfigurationInventory inventory,
        Func<GenreChangeRequest, Task<GenreChangePreview>> prepare,
        Func<GenreChangePreview, Task<GenreCatalogSnapshot>> apply,
        Func<Task<GenreConfigurationInventory>> loadSavedConfiguration,
        Func<AudioTierLabels, AudioTierLabels, Task<GenreCatalogSnapshot>> applyTierNames,
        Func<IReadOnlyList<GenreNavigationEntry>, IReadOnlyList<GenreNavigationEntry>, Task<GenreCatalogSnapshot>> applyNavigation)
    {
        this.inventory = inventory;
        this.prepare = prepare;
        this.apply = apply;
        this.loadSavedConfiguration = loadSavedConfiguration;
        TierNames = new TierNamesViewModel(TierLabels, (expected, desired) =>
            CommitSettingsAsync(() => applyTierNames(expected, desired), "Tier names saved."));
        Navigation = new GenreLayoutViewModel(Catalog, (expected, desired) =>
            CommitSettingsAsync(() => applyNavigation(expected, desired), "Genre order saved."));
        TierNames.PropertyChanged += OnSectionDraftChanged;
        Navigation.PropertyChanged += OnSectionDraftChanged;
        AddCommand = new RelayCommand(StartNew, () => CanEditGenres);
        EditCommand = new RelayCommand(() => BeginDraft(SelectedGenre!, retire: false), () => CanEditGenres && SelectedGenre is not null);
        DeleteCommand = new RelayCommand(() => BeginDraft(SelectedGenre!, retire: true), () => CanEditGenres && SelectedGenre is not null);
        AddSourceCommand = new RelayCommand(AddBlankSource, () => IsEditing && !IsBusy);
        CancelDraftCommand = new RelayCommand(CancelDraft, () => HasDraft && !IsBusy);
        BackCommand = new RelayCommand(ReturnToDraft, () => IsReviewing && !IsBusy);
        ReviewCommand = new AsyncRelayCommand(ReviewAsync, () => !IsBusy && IsPreparingChange && (!IsDeleting || DeleteDestination is not null));
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, () => IsReviewing && !IsBusy);
        ReloadSavedConfigurationCommand = new AsyncRelayCommand(RetryOverviewAsync, () => NeedsRefresh && !IsBusy);
    }

    public TierNamesViewModel TierNames { get; }
    public GenreLayoutViewModel Navigation { get; }
    public GenreCatalogSnapshot Catalog => inventory.Catalog;
    public AudioTierLabels TierLabels => Catalog.TierLabels;
    public IReadOnlyList<GenreTierOption> TierOptions => AudioTierLabels.Roles
        .Select(role => new GenreTierOption(role, TierLabels.For(role))).ToArray();
    public ObservableCollection<GenreSourceEditorRow> SourceRows { get; } = [];
    public IReadOnlyList<GenreDeleteDestination> DeleteDestinations { get; private set; } = [];
    public GenreCatalogSnapshot? CommittedCatalog { get; private set; }
    public GenreManagementResult? CommittedResult => CommittedCatalog is { } catalog
        ? new(catalog, NeedsRefresh ? null : inventory.Bindings.Where(binding => binding.IsEnabled).Select(binding => binding.Root).ToArray())
        : null;
    public RelayCommand AddCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand AddSourceCommand { get; }
    public RelayCommand CancelDraftCommand { get; }
    public RelayCommand BackCommand { get; }
    public AsyncRelayCommand ReviewCommand { get; }
    public AsyncRelayCommand ApplyCommand { get; }
    public AsyncRelayCommand ReloadSavedConfigurationCommand { get; }

    public GenreManagementTab SelectedTab
    {
        get => selectedTab;
        set
        {
            if (CanManage && SetProperty(ref selectedTab, value))
            {
                LoadSourceRows();
                Error = null;
                ConfigurationStatus = null;
                NotifyStage();
            }
        }
    }

    public GenreDefinition? SelectedGenre => Navigation.SelectedItem?.Entry.GenreKey is { } key
        ? Catalog.FindActive(new TrackGenre(key)) : null;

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
    public bool ShowSavedOverview => SelectedTab == GenreManagementTab.Genres && IsBrowsing && !NeedsRefresh;
    public bool CanManage => !IsBusy && !NeedsRefresh && !HasDraft && !TierNames.HasChanges && !Navigation.HasChanges;
    public bool CanArrangeGenres => ShowSavedOverview && !IsBusy;
    public bool CanOpenTiers => SelectedTab == GenreManagementTab.Tiers || CanManage;
    public bool CanOpenGenres => SelectedTab == GenreManagementTab.Genres || CanManage;
    public bool CanOpenFoldersWithoutGenre => IsFoldersTab || CanManage;
    public bool IsEditing => !NeedsRefresh && review is null && !retireDraft && (draft is not null || IsFoldersTab);
    public bool IsEditingGenre => IsEditing && draft is not null;
    public bool IsDeleting => draft is not null && review is null && retireDraft;
    public bool IsReviewing => review is not null;
    public bool HasDraft => draft is not null || review is not null || IsFoldersTab && !savedUngenredSources.SequenceEqual(ReadSourceDraft());
    public bool IsPreparingChange => HasDraft && (IsEditing || IsDeleting);
    public string DraftTitle => retireDraft ? $"Delete {draft?.Name}"
        : draft is { } definition && Catalog.FindActive(definition.Key) is { } genre ? $"Edit {genre.Name}" : "Add genre";
    public string ApplyLabel => retireDraft ? "Delete genre" : "Apply changes";
    private bool IsFoldersTab => SelectedTab == GenreManagementTab.FoldersWithoutGenre;
    private bool CanEditGenres => SelectedTab == GenreManagementTab.Genres && CanManage;
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanInteract));
                NotifyPendingChanges();
            }
        }
    }
    public bool NeedsRefresh
    {
        get => needsRefresh;
        private set
        {
            if (SetProperty(ref needsRefresh, value))
            {
                NotifyStage();
            }
        }
    }
    public bool CanInteract => !IsBusy;
    public string? Error { get => error; private set => SetProperty(ref error, value); }
    public string? ConfigurationStatus { get => configurationStatus; private set => SetProperty(ref configurationStatus, value); }
    public IReadOnlyList<string> ReviewDetails { get; private set; } = [];

    public bool HasSelectedGenre => SelectedGenre is not null;
    public string? SavedHeading => SelectedGenre?.Name;
    public string? SavedDetails => SelectedGenre is { } genre
        ? $"{genre.Type} genre{Environment.NewLine}{DescribePolicy(genre.CreditPolicy)}" : null;

    public IReadOnlyList<GenreSourceSummaryRow> SavedSourceRows => SelectedGenre is { } genre
        ? inventory.Bindings.Where(binding => binding.IsEnabled && binding.Root.GenreKey == genre.Key)
            .Select(binding => new GenreSourceSummaryRow(TierLabels.For(binding.Root.Role),
                binding.Root.RootPath, binding.Root.IsUnavailable)).ToArray()
        : [];

    public bool HasSavedSources => SavedSourceRows.Count > 0;
    public bool ShowNoSavedSources => !HasSavedSources;

    public string InactiveSourceHistory => SelectedGenre is { } genre ? DescribeInactiveSources(genre.Key) : string.Empty;
    public bool HasInactiveSourceHistory => InactiveSourceHistory.Length > 0;

    public string InactiveSourcesWithoutGenre => DescribeInactiveSources(null);
    public bool HasInactiveSourcesWithoutGenre => InactiveSourcesWithoutGenre.Length > 0;

    private string DescribeInactiveSources(TrackGenre? key) => string.Join(Environment.NewLine, inventory.Bindings
        .Where(binding => !binding.IsEnabled && binding.Root.GenreKey == key)
        .Select(binding => binding.Root)
        .GroupBy(root => root.Role)
        .SelectMany(tier => tier.DistinctBy(root => AudioStorageRootBinding.TryNormalizeAbsolutePath(root.RootPath, out var path)
            ? path : root.RootPath, StringComparer.OrdinalIgnoreCase))
        .Select(DescribeSource));

    private static IReadOnlyList<GenreDefinition> GetOrderedGenres(GenreCatalogSnapshot catalog) =>
        catalog.NavigationLayout.Where(entry => entry.GenreKey is not null)
            .Select(entry => catalog.FindActive(new TrackGenre(entry.GenreKey!))!).ToArray();

    private void StartNew() => BeginDraft(new GenreDefinition(new TrackGenre($"user-{Guid.NewGuid():N}"),
        string.Empty, GenreType.Disc, GenreCreditPolicy.RequireComposerOrPerformer), retire: false);

    private void BeginDraft(GenreDefinition definition, bool retire)
    {
        draft = definition;
        retireDraft = retire;
        Name = definition.Name;
        Type = definition.Type;
        CreditPolicy = definition.CreditPolicy;
        DeleteDestination = null;
        DeleteDestinations = retire
            ? new[] { new GenreDeleteDestination(TrackGenre.Unassigned, "Leave tracks Unassigned") }
                .Concat(GetOrderedGenres(Catalog).Where(genre => genre.Key != definition.Key)
                    .Select(genre => new GenreDeleteDestination(genre.Key, $"Reassign to {genre.Name}"))).ToArray()
            : [];
        OnPropertyChanged(nameof(DeleteDestinations));
        LoadSourceRows();
        Error = null;
        ConfigurationStatus = null;
        NotifyStage();
    }

    // Opens an editable copy of the active source rows for the current section.
    private void LoadSourceRows()
    {
        foreach (var row in SourceRows)
        {
            row.PropertyChanged -= OnSourceRowChanged;
        }
        SourceRows.Clear();
        if (!retireDraft && (draft is not null || IsFoldersTab))
        {
            foreach (var binding in inventory.Bindings.Where(binding => binding.IsEnabled && binding.Root.GenreKey == draft?.Key))
            {
                AddSource(binding.Root.RootPath, binding.Root.Role, binding.Root.IsUnavailable);
            }
        }
        savedUngenredSources = IsFoldersTab ? ReadSourceDraft().ToArray() : [];
    }

    private IEnumerable<GenreSourceDraft> ReadSourceDraft() => SourceRows.Select(row => new GenreSourceDraft(row.Path, row.Tier));

    private void AddBlankSource()
    {
        AddSource(string.Empty, AudioStorageRootRole.Curated, false);
        NotifySourceDraft();
    }

    private void AddSource(string path, AudioStorageRootRole tier, bool unavailable)
    {
        var row = new GenreSourceEditorRow(path, tier, unavailable, RemoveSource);
        row.PropertyChanged += OnSourceRowChanged;
        SourceRows.Add(row);
    }

    private void RemoveSource(GenreSourceEditorRow row)
    {
        row.PropertyChanged -= OnSourceRowChanged;
        SourceRows.Remove(row);
        NotifySourceDraft();
    }

    private void OnSourceRowChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(GenreSourceEditorRow.Path) or nameof(GenreSourceEditorRow.Tier))
        {
            NotifySourceDraft();
        }
    }

    private void NotifySourceDraft()
    {
        if (IsFoldersTab)
        {
            OnPropertyChanged(nameof(HasDraft));
            OnPropertyChanged(nameof(IsPreparingChange));
            NotifyPendingChanges();
        }
    }

    private void CancelDraft()
    {
        draft = null;
        review = null;
        retireDraft = false;
        LoadSourceRows();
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
                    Sources: ReadSourceDraft().ToArray());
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
        if (review is not { } approved)
        {
            return;
        }

        IsBusy = true;
        Error = null;
        try
        {
            var committed = await apply(approved);
            var definition = approved.Request.Definition;
            var selectedGenreKey = definition is { IsRetired: true } ? approved.Request.ReassignTo : definition?.Key;
            var selection = selectedGenreKey is { } key ? GenreNavigationEntry.ForGenre(key) : Navigation.SelectedItem?.Entry;
            var status = definition switch
            {
                null => $"{FoldersWithoutGenre} saved.",
                { IsRetired: true } => $"'{definition.Name}' deleted.",
                _ => $"'{definition.Name}' saved."
            };
            await ShowCommittedOverviewAsync(committed, selection, status);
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

    // Records the confirmed commit before reloading so a display error cannot lose the saved result.
    private async Task ShowCommittedOverviewAsync(GenreCatalogSnapshot committed, GenreNavigationEntry? selection, string status)
    {
        CommittedCatalog = committed;
        selectionAfterReload = selection;
        NeedsRefresh = true;
        CancelDraft();
        ConfigurationStatus = status;
        await RefreshSavedOverviewAsync();
    }

    private async Task RefreshSavedOverviewAsync()
    {
        try
        {
            var saved = await loadSavedConfiguration();
            inventory = saved;
            CommittedCatalog = saved.Catalog;
            TierNames.LoadSaved(saved.Catalog.TierLabels);
            Navigation.LoadSaved(saved.Catalog, selectionAfterReload);
            LoadSourceRows();
            OnPropertyChanged(nameof(TierLabels));
            OnPropertyChanged(nameof(TierOptions));
            OnPropertyChanged(nameof(InactiveSourcesWithoutGenre));
            OnPropertyChanged(nameof(HasInactiveSourcesWithoutGenre));
            NotifySavedOverview();
            NeedsRefresh = false;
        }
        catch (Exception exception)
        {
            Error = $"Could not reload the saved settings. {exception.Message}";
        }
    }

    private async Task RetryOverviewAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            await RefreshSavedOverviewAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Commits an inline settings draft and refreshes the inventory while its section stays open.
    private async Task CommitSettingsAsync(Func<Task<GenreCatalogSnapshot>> applySettings, string status)
    {
        IsBusy = true;
        Error = null;
        ConfigurationStatus = null;
        try
        {
            var committed = await applySettings();
            await ShowCommittedOverviewAsync(committed, Navigation.SelectedItem?.Entry, status);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Runs file actions within the same management session.
    public async Task RunConfigurationActionAsync(
        Func<Task<(GenreCatalogSnapshot? Committed, string? Status)>> action)
    {
        if (!CanManage)
        {
            return;
        }
        IsBusy = true;
        Error = null;
        ConfigurationStatus = null;
        try
        {
            var (committed, status) = await action();
            if (committed is not null)
            {
                await ShowCommittedOverviewAsync(committed, Navigation.SelectedItem?.Entry, status ?? "Configuration saved.");
            }
            else
            {
                ConfigurationStatus = status;
            }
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
                : Catalog.Display(preview.Request.ReassignTo!.Value);
            var tracks = preview.TrackCount == 1 ? "1 track" : $"{preview.TrackCount} tracks";
            var discs = preview.DiscCount == 1 ? "1 disc" : $"{preview.DiscCount} discs";
            yield return $"Delete '{definition.Name}' and assign {tracks} across {discs} to '{destination}'.";
        }
        else
        {
            var added = Catalog.Find(definition.Key) is null;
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
            var owner = source.GenreKey is { } genre ? $" for '{Catalog.Display(genre)}'" : string.Empty;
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

    private void NotifySavedOverview()
    {
        OnPropertyChanged(nameof(SelectedGenre));
        OnPropertyChanged(nameof(HasSelectedGenre));
        OnPropertyChanged(nameof(SavedHeading));
        OnPropertyChanged(nameof(SavedDetails));
        OnPropertyChanged(nameof(SavedSourceRows));
        OnPropertyChanged(nameof(HasSavedSources));
        OnPropertyChanged(nameof(ShowNoSavedSources));
        OnPropertyChanged(nameof(InactiveSourceHistory));
        OnPropertyChanged(nameof(HasInactiveSourceHistory));
    }

    private void OnSectionDraftChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(GenreLayoutViewModel.HasChanges))
        {
            NotifyPendingChanges();
        }
        else if (ReferenceEquals(sender, Navigation) && args.PropertyName == nameof(GenreLayoutViewModel.SelectedItem))
        {
            NotifySavedOverview();
            EditCommand.RaiseCanExecuteChanged();
            DeleteCommand.RaiseCanExecuteChanged();
        }
    }

    private void NotifyStage()
    {
        OnPropertyChanged(nameof(IsBrowsing));
        OnPropertyChanged(nameof(ShowSavedOverview));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsEditingGenre));
        OnPropertyChanged(nameof(IsDeleting));
        OnPropertyChanged(nameof(IsReviewing));
        OnPropertyChanged(nameof(HasDraft));
        OnPropertyChanged(nameof(IsPreparingChange));
        OnPropertyChanged(nameof(DraftTitle));
        OnPropertyChanged(nameof(ApplyLabel));
        NotifyPendingChanges();
    }

    private void NotifyPendingChanges()
    {
        OnPropertyChanged(nameof(CanManage));
        OnPropertyChanged(nameof(CanArrangeGenres));
        OnPropertyChanged(nameof(CanOpenTiers));
        OnPropertyChanged(nameof(CanOpenGenres));
        OnPropertyChanged(nameof(CanOpenFoldersWithoutGenre));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        AddCommand.RaiseCanExecuteChanged();
        EditCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
        AddSourceCommand.RaiseCanExecuteChanged();
        CancelDraftCommand.RaiseCanExecuteChanged();
        BackCommand.RaiseCanExecuteChanged();
        ReviewCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();
        ReloadSavedConfigurationCommand.RaiseCanExecuteChanged();
    }
}

// Identifies which section owns the visible editing controls in Manage Genres.
public enum GenreManagementTab
{
    Tiers,
    Genres,
    FoldersWithoutGenre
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
