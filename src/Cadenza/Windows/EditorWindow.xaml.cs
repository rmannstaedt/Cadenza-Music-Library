using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Hosts the detached editor and owns WPF focus, lookup commits, and native close events.
public partial class EditorWindow : Window
{
    private const int MaxAutomaticSuggestionCount = 5;
    private readonly DiscEditorWorkspaceViewModel viewModel;
    private readonly Func<Task<bool>> confirmExternalCloseAsync;
    private bool closingFromViewModel;
    private bool closeConfirmed;
    private readonly PerformerTextCompletion performerTextCompletion = new();
    private bool updatingEditableLookupText;

    public bool IsClosing { get; private set; }

    // Connects the saved-draft lifecycle to WPF control events and the shell's close confirmation.
    public EditorWindow(
        DiscEditorWorkspaceViewModel viewModel,
        Func<Task<bool>> confirmExternalCloseAsync)
    {
        WindowResizeHitTarget.Attach(this);
        this.viewModel = viewModel;
        this.confirmExternalCloseAsync = confirmExternalCloseAsync;
        DataContext = viewModel;
        InitializeComponent();
        ContentRendered += OnContentRendered;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    // Closes the window after the view model has already resolved pending edits.
    public void CloseFromViewModel()
    {
        closingFromViewModel = true;
        Close();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (!closingFromViewModel
            && !closeConfirmed
            && viewModel.IsEditorOpen
            && viewModel.HasUnsavedChanges)
        {
            e.Cancel = true;

            if (await confirmExternalCloseAsync())
            {
                closeConfirmed = true;
                IsClosing = true;
                viewModel.CloseEditor();
                _ = Dispatcher.InvokeAsync(Close, DispatcherPriority.Background);
            }

            return;
        }

        IsClosing = true;
        viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        if (!closingFromViewModel && viewModel.IsEditorOpen)
        {
            viewModel.CloseEditor();
        }

        base.OnClosing(e);
    }

    private void OnContentRendered(object? sender, EventArgs e)
    {
        ResetEditableLookupControls();
        FocusInitialField();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DiscEditorWorkspaceViewModel.SelectedDisc)
            or nameof(DiscEditorWorkspaceViewModel.SelectedTrack))
        {
            ResetEditableLookupControls();
        }

        if (e.PropertyName is nameof(DiscEditorWorkspaceViewModel.ShouldFocusDiscTitle)
            or nameof(DiscEditorWorkspaceViewModel.ShouldFocusTrackTitle)
            or nameof(DiscEditorWorkspaceViewModel.ShouldFocusDiscIndex))
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (IsActive)
                {
                    FocusInitialField();
                }
            });
        }
    }

    private void FocusInitialField()
    {
        if (viewModel.ShouldFocusDiscIndex)
        {
            DiscIndexBox.Focus();
            DiscIndexBox.SelectAll();
            return;
        }

        if (viewModel.ShouldFocusDiscTitle)
        {
            DiscTitleBox.Focus();
            DiscTitleBox.CaretIndex = 0;
            return;
        }

        if (viewModel.ShouldFocusTrackTitle)
        {
            TrackTitleBox.Focus();
            TrackTitleBox.SelectAll();
        }
    }

    private void OnEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!IsEscapeKey(e))
        {
            return;
        }

        e.Handled = true;
        Close();
    }

    private void OnCloseButtonClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnPerformedByKeywordsClick(object sender, RoutedEventArgs e)
    {
        if (viewModel.SelectedTrack is null)
        {
            return;
        }

        var selectorViewModel = new PerformerKeywordSelectionViewModel(
            viewModel.PerformerLookupValues,
            viewModel.SelectedTrack.PerformedBy);
        var selectorWindow = new PerformerKeywordWindow(selectorViewModel)
        {
            Owner = this
        };

        if (selectorWindow.ShowDialog() == true)
        {
            viewModel.SelectedTrack.PerformedBy = string.Join(Environment.NewLine, selectorViewModel.SelectedValues);
            PerformedByBox.Focus();
            PerformedByBox.CaretIndex = PerformedByBox.Text.Length;
        }
    }

    private void OnSelectAllTextBoxGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            textBox.SelectAll();
        }
    }

    // Updates suggestions from deliberate text input while preserving the text box's value and caret.
    private void OnEditableLookupTextChanged(object sender, TextChangedEventArgs e)
    {
        if (updatingEditableLookupText
            || sender is not ComboBox comboBox
            || e.OriginalSource is not TextBox textBox
            || !comboBox.IsKeyboardFocusWithin
            || textBox.SelectionLength > 0
            || !TryGetLookupField(comboBox, out var field))
        {
            return;
        }

        var typedText = textBox.Text;
        var caretIndex = textBox.CaretIndex;

        updatingEditableLookupText = true;
        try
        {
            var matchCount = viewModel.UpdateLookupSuggestions(field, typedText);
            comboBox.SelectedIndex = -1;
            var shouldOpen = !string.IsNullOrWhiteSpace(typedText)
                && matchCount is > 0 and <= MaxAutomaticSuggestionCount;
            comboBox.IsDropDownOpen = shouldOpen;
            PreserveEditableLookupText(comboBox, textBox, typedText, caretIndex);

            if (shouldOpen)
            {
                _ = Dispatcher.InvokeAsync(
                    () => CollapseEditableLookupSelection(comboBox, textBox, typedText, caretIndex),
                    DispatcherPriority.Input);
            }
        }
        finally
        {
            updatingEditableLookupText = false;
        }
    }

    private void OnEditableLookupSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updatingEditableLookupText
            || sender is not ComboBox { SelectedItem: not null } comboBox
            || (!comboBox.IsKeyboardFocusWithin && !comboBox.IsDropDownOpen))
        {
            return;
        }

        AcceptLookupSelection(comboBox, comboBox.SelectedItem);
    }

    private void OnEditableLookupPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not ComboBox comboBox
            || !comboBox.IsDropDownOpen
            || Keyboard.Modifiers is not ModifierKeys.None
            || GetKey(e) is not (Key.Enter or Key.Return or Key.Tab))
        {
            return;
        }

        var selectedItem = GetCurrentLookupChoice(comboBox);

        if (selectedItem is not null)
        {
            AcceptLookupSelection(comboBox, selectedItem);
        }

        comboBox.IsDropDownOpen = false;
        e.Handled = GetKey(e) is Key.Enter or Key.Return;
    }

    private static object? GetCurrentLookupChoice(ComboBox comboBox)
    {
        if (comboBox.SelectedItem is not null)
        {
            return comboBox.SelectedItem;
        }

        if (Keyboard.FocusedElement is ComboBoxItem { Content: not null } focusedItem
            && comboBox.Items.Contains(focusedItem.Content))
        {
            return focusedItem.Content;
        }

        return comboBox.Items.Count > 0 ? comboBox.Items[0] : null;
    }

    // Resets transient lookup state as a draft changes so old control state cannot write to the new record.
    private void ResetEditableLookupControls()
    {
        if (IsClosing)
        {
            return;
        }

        updatingEditableLookupText = true;
        try
        {
            foreach (var comboBox in GetEditableLookupComboBoxes())
            {
                if (TryGetLookupField(comboBox, out var field))
                {
                    viewModel.ResetLookupSuggestions(field);
                }

                comboBox.IsDropDownOpen = false;
                comboBox.SelectedIndex = -1;
                comboBox.GetBindingExpression(ComboBox.TextProperty)?.UpdateTarget();
            }
        }
        finally
        {
            updatingEditableLookupText = false;
        }
    }

    private IEnumerable<ComboBox> GetEditableLookupComboBoxes()
    {
        yield return FiledUnderBox;
        yield return DiscLabelBox;
        yield return SoundQualityBox;
        yield return FileSampleRateBox;
        yield return FileBitDepthBox;
        yield return FileCodecBox;
        yield return FileBitRateBox;
        yield return ComposerBox;
        yield return ConductorBox;
        yield return OrchestraBox;
    }

    private void OnEditableLookupLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not ComboBox comboBox || !TryGetLookupField(comboBox, out var field))
        {
            return;
        }

        var discAtFocusLoss = viewModel.SelectedDisc;
        var trackAtFocusLoss = viewModel.SelectedTrack;
        var textAtFocusLoss = comboBox.Text;

        _ = Dispatcher.InvokeAsync(
            () =>
            {
                // Selection can change while this deferred WPF cleanup is queued. In that case,
                // restoring the old control text would write it into the newly selected model.
                if (!comboBox.IsKeyboardFocusWithin
                    && ReferenceEquals(viewModel.SelectedDisc, discAtFocusLoss)
                    && ReferenceEquals(viewModel.SelectedTrack, trackAtFocusLoss))
                {
                    RestoreFullLookup(comboBox, field, textAtFocusLoss);
                }
            },
            DispatcherPriority.Input);
    }

    // Commits a deliberate lookup choice through the editor binding rather than through currency changes.
    private void AcceptLookupSelection(ComboBox comboBox, object selectedItem)
    {
        var acceptedText = selectedItem is EditorLookupValue lookupValue
            ? lookupValue.DisplayValue
            : selectedItem.ToString() ?? string.Empty;

        updatingEditableLookupText = true;
        try
        {
            comboBox.Text = acceptedText;
            if (comboBox.Template.FindName("PART_EditableTextBox", comboBox) is TextBox textBox)
            {
                textBox.Text = acceptedText;
                textBox.CaretIndex = acceptedText.Length;
            }

            comboBox.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
        }
        finally
        {
            updatingEditableLookupText = false;
        }
    }

    private void RestoreFullLookup(ComboBox comboBox, EditorLookupField field, string currentText)
    {
        updatingEditableLookupText = true;
        try
        {
            viewModel.ResetLookupSuggestions(field);
            comboBox.Text = currentText;
            comboBox.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
        }
        finally
        {
            updatingEditableLookupText = false;
        }
    }

    // Restores the typed text and caret without replacing the active editable binding.
    private static void PreserveEditableLookupText(
        ComboBox comboBox,
        TextBox textBox,
        string typedText,
        int caretIndex)
    {
        comboBox.Text = typedText;
        if (!string.Equals(textBox.Text, typedText, StringComparison.CurrentCulture))
        {
            textBox.Text = typedText;
        }

        textBox.Select(Math.Min(caretIndex, typedText.Length), 0);
        comboBox.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
    }

    private static void CollapseEditableLookupSelection(
        ComboBox comboBox,
        TextBox textBox,
        string typedText,
        int caretIndex)
    {
        if (comboBox.IsKeyboardFocusWithin
            && string.Equals(textBox.Text, typedText, StringComparison.CurrentCulture))
        {
            textBox.Select(Math.Min(caretIndex, typedText.Length), 0);
        }
    }

    private static bool TryGetLookupField(ComboBox comboBox, out EditorLookupField field)
    {
        field = comboBox.Name switch
        {
            nameof(FiledUnderBox) => EditorLookupField.FiledUnder,
            nameof(DiscLabelBox) => EditorLookupField.Label,
            nameof(SoundQualityBox) => EditorLookupField.SoundQuality,
            nameof(FileSampleRateBox) => EditorLookupField.FileSampleRate,
            nameof(FileBitDepthBox) => EditorLookupField.FileBitDepth,
            nameof(FileCodecBox) => EditorLookupField.FileCodec,
            nameof(FileBitRateBox) => EditorLookupField.FileBitRate,
            nameof(ComposerBox) => EditorLookupField.Composer,
            nameof(ConductorBox) => EditorLookupField.Conductor,
            nameof(OrchestraBox) => EditorLookupField.Orchestra,
            _ => default
        };

        return comboBox.Name is nameof(FiledUnderBox)
            or nameof(DiscLabelBox)
            or nameof(SoundQualityBox)
            or nameof(FileSampleRateBox)
            or nameof(FileBitDepthBox)
            or nameof(FileCodecBox)
            or nameof(FileBitRateBox)
            or nameof(ComposerBox)
            or nameof(ConductorBox)
            or nameof(OrchestraBox);
    }

    private void OnPerformedByTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox textBox || !textBox.IsKeyboardFocusWithin)
        {
            return;
        }

        performerTextCompletion.OnTextChanged(textBox, e, viewModel.PerformerLookupValues);
    }

    private void OnPerformedByPreviewKeyDown(object sender, KeyEventArgs e)
    {
        HandlePerformedByLineBreakKey(sender, e);
    }

    private void OnPerformedByKeyDown(object sender, KeyEventArgs e)
    {
        HandlePerformedByLineBreakKey(sender, e);
    }

    private static void HandlePerformedByLineBreakKey(object sender, KeyEventArgs e)
    {
        if (!IsLineBreakKey(e) || sender is not TextBox textBox)
        {
            return;
        }

        InsertLineBreak(textBox);
        e.Handled = true;
    }

    private static bool IsLineBreakKey(KeyEventArgs e)
    {
        return GetKey(e) is Key.Enter or Key.Return;
    }

    private static bool IsEscapeKey(KeyEventArgs e)
    {
        return GetKey(e) == Key.Escape;
    }

    private static Key GetKey(KeyEventArgs e)
    {
        return e.Key switch
        {
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.System => e.SystemKey,
            _ => e.Key
        };
    }

    private static void InsertLineBreak(TextBox textBox)
    {
        var selectionStart = textBox.SelectionStart;
        textBox.SelectedText = Environment.NewLine;
        textBox.CaretIndex = selectionStart + Environment.NewLine.Length;
    }
}
