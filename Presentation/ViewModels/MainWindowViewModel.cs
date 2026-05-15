using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class MainWindowViewModel : ObservableObject
{
    private bool isBusy;
    private string statusMessage = "Ready";
    private string? errorMessage;
    private readonly IEditorSelectionChangePrompt editorSelectionChangePrompt;
    private LibraryViewRow? acceptedSelectedRow;
    private bool isRestoringSelection;

    public MainWindowViewModel(
        IMusicLibraryQueryService queryService,
        IMusicLibraryEditingService editingService,
        IUserSettingsStore userSettingsStore,
        IEditorSelectionChangePrompt? editorSelectionChangePrompt = null,
        IUiRenderScheduler? uiRenderScheduler = null,
        LibraryRowsLoader? rowsLoader = null)
    {
        this.editorSelectionChangePrompt = editorSelectionChangePrompt ?? new DefaultEditorSelectionChangePrompt();
        rowsLoader ??= new LibraryRowsLoader(
            queryService,
            uiRenderScheduler ?? ImmediateUiRenderScheduler.Instance);
        Browser = new LibraryBrowserViewModel(
            rowsLoader,
            userSettingsStore,
            RunBusyAsync,
            CanRunCommand,
            SetStatusMessage,
            SetErrorMessage);
        ColumnLayout = new LibraryColumnLayoutViewModel(Browser.SelectedView, userSettingsStore, SetErrorMessage);
        Editor = new DiscEditorWorkspaceViewModel(
            editingService,
            RunBusyAsync,
            CanRunCommand,
            Browser.ReloadRowsAsync,
            Browser.ReloadRowsAndSelectAsync,
            SetStatusMessage);

        Browser.SelectedViewChanged += OnBrowserSelectedViewChanged;
        Browser.SelectedRowChanged += OnBrowserSelectedRowChanged;
    }

    public LibraryBrowserViewModel Browser { get; }

    public LibraryColumnLayoutViewModel ColumnLayout { get; }

    public DiscEditorWorkspaceViewModel Editor { get; }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                Browser.RefreshCommands();
                Editor.RefreshCommands();
            }
        }
    }

    public string StatusMessage
    {
        get => statusMessage;
        private set => SetProperty(ref statusMessage, value);
    }

    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    public Task InitializeAsync()
    {
        return Browser.InitializeAsync();
    }

    public async Task<bool> ConfirmEditorExternalCloseAsync()
    {
        if (!Editor.HasUnsavedChanges)
        {
            return true;
        }

        var choice = await editorSelectionChangePrompt.ConfirmSelectionChangeAsync();

        if (choice == EditorSelectionChangeChoice.Cancel)
        {
            return false;
        }

        return choice != EditorSelectionChangeChoice.Save
            || await Editor.SaveCurrentForSelectionChangeAsync();
    }

    private bool CanRunCommand()
    {
        return !IsBusy;
    }

    private void SetStatusMessage(string message)
    {
        StatusMessage = message;
    }

    private void SetErrorMessage(string message)
    {
        ErrorMessage = message;
    }

    private void OnBrowserSelectedViewChanged(object? sender, LibraryViewOption viewOption)
    {
        ColumnLayout.SelectView(viewOption);
    }

    private async void OnBrowserSelectedRowChanged(object? sender, LibraryViewRow? row)
    {
        if (isRestoringSelection)
        {
            return;
        }

        if (Editor.IsEditorOpen && !HasSameRowIdentity(acceptedSelectedRow, row))
        {
            if (!await ConfirmEditorSelectionChangeAsync(row))
            {
                return;
            }
        }

        acceptedSelectedRow = row;
        Editor.SelectRow(row);

        if (!Editor.IsEditorOpen && row is not null)
        {
            StatusMessage = $"Selected {row.DiscTitle}";
        }
    }

    private async Task<bool> ConfirmEditorSelectionChangeAsync(LibraryViewRow? requestedRow)
    {
        if (!Editor.HasUnsavedChanges)
        {
            await LoadEditorForAcceptedSelectionAsync(requestedRow);
            return true;
        }

        if (!await ConfirmEditorExternalCloseAsync())
        {
            RestoreAcceptedSelection();
            return false;
        }

        await LoadEditorForAcceptedSelectionAsync(requestedRow);
        return true;
    }

    private async Task LoadEditorForAcceptedSelectionAsync(LibraryViewRow? row)
    {
        if (row is null)
        {
            Editor.SelectRow(null);
            return;
        }

        Editor.SelectRow(row);

        if (row.TrackId is not null)
        {
            await Editor.OpenEditTrackForCurrentSelectionAsync();
        }
    }

    private void RestoreAcceptedSelection()
    {
        isRestoringSelection = true;

        try
        {
            Browser.RestoreSelectedRow(acceptedSelectedRow);
            Editor.SelectRow(acceptedSelectedRow);
        }
        finally
        {
            isRestoringSelection = false;
        }
    }

    private static bool HasSameRowIdentity(LibraryViewRow? left, LibraryViewRow? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        return left.DiscId == right.DiscId
            && left.TrackId == right.TrackId;
    }

    private async Task RunBusyAsync(Func<Task> action)
    {
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            await action();
        }
        catch (MusicLibraryValidationException exception)
        {
            ErrorMessage = string.Join(Environment.NewLine, exception.Errors);
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
