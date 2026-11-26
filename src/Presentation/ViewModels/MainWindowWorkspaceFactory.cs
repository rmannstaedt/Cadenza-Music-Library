using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Supplies the editor's shell callbacks for busy state, row reload, and status updates.
public sealed record DiscEditorWorkspaceInteractions(
    Func<Func<Task>, Task> RunBusyAsync,
    Func<bool> CanRunCommand,
    Func<Task> ReloadRowsAsync,
    Func<EditorBrowserReloadRequest, Task> ReloadRowsAndSelectAsync,
    Action<string> SetStatusMessage,
    Func<DeletePlanModel, Task> ReloadRowsAfterDeleteAsync,
    Func<Task> GoToDiscAsync);

// Composes the two workspace factories used by the main coordination view model.
public sealed class MainWindowWorkspaceFactory
{
    private readonly FolderTreeWorkspaceFactory folderTreeFactory;
    private readonly DiscEditorWorkspaceFactory editorFactory;

    public MainWindowWorkspaceFactory(
        FolderTreeWorkspaceFactory folderTreeFactory,
        DiscEditorWorkspaceFactory editorFactory)
    {
        this.folderTreeFactory = folderTreeFactory;
        this.editorFactory = editorFactory;
    }

    // Builds the available physical workspaces and routes their edit requests back to the shell.
    public Dictionary<string, FolderTreeWorkspaceViewModel> CreateFolderTreeWorkspaces(
        Func<FolderTreeRowViewModel, Task> editCatalogEntryAsync, GenreCatalogSnapshot? catalog = null) =>
        folderTreeFactory.CreateAll(editCatalogEntryAsync, catalog);

    public void UpdateFolderTreeWorkspaces(
        Dictionary<string, FolderTreeWorkspaceViewModel> existing, GenreCatalogSnapshot catalog,
        Func<FolderTreeRowViewModel, Task> editCatalogEntryAsync)
    {
        folderTreeFactory.UpdateGenres(existing, catalog, editCatalogEntryAsync);
        foreach (var workspace in existing.Values)
        {
            workspace.SetTierLabels(catalog.TierLabels);
        }
    }

    // Connects a detached editor workspace to the owning shell's interactions.
    public DiscEditorWorkspaceViewModel CreateEditor(DiscEditorWorkspaceInteractions interactions) =>
        editorFactory.Create(interactions);
}

// Builds one Folder Tree workspace per available genre plus the combined Music workspace.
public sealed class FolderTreeWorkspaceFactory
{
    private readonly IUserSettingsStore userSettingsStore;
    private readonly AudioLocationPresentationService? audioLocations;
    private readonly IAudioFolderTransformationPlanningService? transformationPlanningService;
    private readonly IAudioFolderTransformationExecutionService? transformationExecutionService;
    private readonly IPathRevealService? pathRevealService;
    private readonly IExternalAudioPlayerService? externalAudioPlayerService;
    private readonly IManagedNotesService? managedNotesService;
    private readonly IAudioLocationForgetConfirmationPrompt? forgetConfirmationPrompt;

    // Captures the shared filepath services that all genre workspaces will use.
    public FolderTreeWorkspaceFactory(
        IUserSettingsStore userSettingsStore,
        AudioLocationPresentationService? audioLocations = null,
        IAudioFolderTransformationPlanningService? transformationPlanningService = null,
        IAudioFolderTransformationExecutionService? transformationExecutionService = null,
        IPathRevealService? pathRevealService = null,
        IExternalAudioPlayerService? externalAudioPlayerService = null,
        IManagedNotesService? managedNotesService = null,
        IAudioLocationForgetConfirmationPrompt? forgetConfirmationPrompt = null)
    {
        this.userSettingsStore = userSettingsStore;
        this.audioLocations = audioLocations;
        this.transformationPlanningService = transformationPlanningService;
        this.transformationExecutionService = transformationExecutionService;
        this.pathRevealService = pathRevealService;
        this.externalAudioPlayerService = externalAudioPlayerService;
        this.managedNotesService = managedNotesService;
        this.forgetConfirmationPrompt = forgetConfirmationPrompt;
    }

    // Creates the workspaces over shared filepath services when physical browsing is configured.
    public Dictionary<string, FolderTreeWorkspaceViewModel> CreateAll(
        Func<FolderTreeRowViewModel, Task> editCatalogEntryAsync, GenreCatalogSnapshot? catalog = null)
    {
        if (audioLocations is null)
        {
            return new Dictionary<string, FolderTreeWorkspaceViewModel>(StringComparer.OrdinalIgnoreCase);
        }

        var workspaces = new Dictionary<string, FolderTreeWorkspaceViewModel>(StringComparer.OrdinalIgnoreCase);
        UpdateGenres(workspaces, catalog ?? GenreCatalogSnapshot.Default, editCatalogEntryAsync);
        workspaces.Add(
            FolderTreeWorkspaceViewModel.AllMusicWorkspaceKey,
            new FolderTreeWorkspaceViewModel(
                audioLocations,
                userSettingsStore,
                transformationPlanningService,
                transformationExecutionService,
                pathRevealService: pathRevealService,
                externalAudioPlayerService: externalAudioPlayerService,
                managedNotesService: managedNotesService,
                forgetConfirmationPrompt: forgetConfirmationPrompt,
                includeAllGenres: true,
                editCatalogEntryAsync: editCatalogEntryAsync));
        foreach (var workspace in workspaces.Values)
        {
            workspace.SetTierLabels((catalog ?? GenreCatalogSnapshot.Default).TierLabels);
        }
        return workspaces;
    }

    // Keeps existing workspaces and detached panes attached to their genre identities across a rename.
    public void UpdateGenres(
        Dictionary<string, FolderTreeWorkspaceViewModel> workspaces, GenreCatalogSnapshot catalog,
        Func<FolderTreeRowViewModel, Task> editCatalogEntryAsync)
    {
        if (audioLocations is null)
        {
            return;
        }

        var activeScopes = catalog.Active.Select(AudioGenreStorageCatalog.ForGenre)
            .ToDictionary(scope => scope.GenreFilter, StringComparer.OrdinalIgnoreCase);
        foreach (var key in workspaces.Keys.Where(key => key != FolderTreeWorkspaceViewModel.AllMusicWorkspaceKey
            && !activeScopes.ContainsKey(key)).ToArray())
        {
            workspaces[key].Dispose();
            workspaces.Remove(key);
        }
        foreach (var scope in activeScopes.Values)
        {
            if (workspaces.TryGetValue(scope.GenreFilter, out var existing))
            {
                existing.UpdateGenreScope(scope);
                continue;
            }

            workspaces.Add(scope.GenreFilter, new FolderTreeWorkspaceViewModel(
                audioLocations, userSettingsStore, transformationPlanningService, transformationExecutionService,
                scope.GenreFilter, pathRevealService, externalAudioPlayerService, managedNotesService,
                forgetConfirmationPrompt, editCatalogEntryAsync: editCatalogEntryAsync, configuredScope: scope));
        }
    }
}

// Constructs the editor workspace with the editing, confirmation, and retained path services it needs.
public sealed class DiscEditorWorkspaceFactory
{
    private readonly ICadenzaEditingService editingService;
    private readonly IDeleteConfirmationPrompt deleteConfirmationPrompt;
    private readonly AudioLocationPresentationService? audioLocations;
    private readonly IPathRevealService? pathRevealService;

    // Supplies editor persistence, confirmation, and physical location actions for new workspaces.
    public DiscEditorWorkspaceFactory(
        ICadenzaEditingService editingService,
        IDeleteConfirmationPrompt? deleteConfirmationPrompt = null,
        AudioLocationPresentationService? audioLocations = null,
        IPathRevealService? pathRevealService = null)
    {
        this.editingService = editingService;
        this.deleteConfirmationPrompt = deleteConfirmationPrompt ?? new DefaultDeleteConfirmationPrompt();
        this.audioLocations = audioLocations;
        this.pathRevealService = pathRevealService;
    }

    // Combines the editor's services and current shell callbacks into a new workspace.
    public DiscEditorWorkspaceViewModel Create(DiscEditorWorkspaceInteractions interactions)
    {
        ArgumentNullException.ThrowIfNull(interactions);
        return new DiscEditorWorkspaceViewModel(
            editingService,
            interactions.RunBusyAsync,
            interactions.CanRunCommand,
            interactions.ReloadRowsAsync,
            interactions.ReloadRowsAndSelectAsync,
            interactions.SetStatusMessage,
            deleteConfirmationPrompt,
            interactions.ReloadRowsAfterDeleteAsync,
            interactions.GoToDiscAsync,
            audioLocations,
            pathRevealService);
    }
}
