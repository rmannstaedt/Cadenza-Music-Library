using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

public sealed record DiscEditorWorkspaceInteractions(
    Func<Func<Task>, Task> RunBusyAsync,
    Func<bool> CanRunCommand,
    Func<Task> ReloadRowsAsync,
    Func<EditorBrowserReloadRequest, Task> ReloadRowsAndSelectAsync,
    Action<string> SetStatusMessage,
    Func<DeletePlanModel, Task> ReloadRowsAfterDeleteAsync,
    Func<Task> GoToDiscAsync);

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

    public Dictionary<string, FolderTreeWorkspaceViewModel> CreateFolderTreeWorkspaces(
        Func<FolderTreeRowViewModel, Task> editCatalogEntryAsync) =>
        folderTreeFactory.CreateAll(editCatalogEntryAsync);

    public DiscEditorWorkspaceViewModel CreateEditor(DiscEditorWorkspaceInteractions interactions) =>
        editorFactory.Create(interactions);
}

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

    public Dictionary<string, FolderTreeWorkspaceViewModel> CreateAll(
        Func<FolderTreeRowViewModel, Task> editCatalogEntryAsync)
    {
        if (audioLocations is null)
        {
            return new Dictionary<string, FolderTreeWorkspaceViewModel>(StringComparer.OrdinalIgnoreCase);
        }

        var workspaces = AudioGenreStorageCatalog.Scopes.ToDictionary(
                scope => scope.GenreFilter,
                scope => new FolderTreeWorkspaceViewModel(
                    audioLocations,
                    userSettingsStore,
                    transformationPlanningService,
                    transformationExecutionService,
                    scope.GenreFilter,
                    pathRevealService,
                    externalAudioPlayerService,
                    managedNotesService,
                    forgetConfirmationPrompt,
                    editCatalogEntryAsync: editCatalogEntryAsync),
                StringComparer.OrdinalIgnoreCase);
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
        return workspaces;
    }

}

public sealed class DiscEditorWorkspaceFactory
{
    private readonly ICadenzaEditingService editingService;
    private readonly IDeleteConfirmationPrompt deleteConfirmationPrompt;
    private readonly AudioLocationPresentationService? audioLocations;
    private readonly IPathRevealService? pathRevealService;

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
