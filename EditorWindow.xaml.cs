using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

public partial class EditorWindow : Window
{
    private readonly DiscEditorWorkspaceViewModel viewModel;
    private readonly Func<Task<bool>> confirmExternalCloseAsync;
    private bool closingFromViewModel;
    private bool closeConfirmed;
    private bool updatingPerformedByText;
    private bool updatingComposerLookupText;

    public bool IsClosing { get; private set; }

    public EditorWindow(
        DiscEditorWorkspaceViewModel viewModel,
        Func<Task<bool>> confirmExternalCloseAsync)
    {
        this.viewModel = viewModel;
        this.confirmExternalCloseAsync = confirmExternalCloseAsync;
        DataContext = viewModel;
        InitializeComponent();
        ContentRendered += OnContentRendered;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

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
        FocusInitialField();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DiscEditorWorkspaceViewModel.ShouldFocusDiscTitle)
            or nameof(DiscEditorWorkspaceViewModel.ShouldFocusTrackTitle))
        {
            Dispatcher.InvokeAsync(FocusInitialField);
        }
    }

    private void FocusInitialField()
    {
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
        if (!IsEscapeKey(e) || IsComboBoxDropDownOpen(e.OriginalSource as DependencyObject))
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

    private void OnComposerLookupTextChanged(object sender, TextChangedEventArgs e)
    {
        if (updatingComposerLookupText
            || sender is not ComboBox comboBox
            || e.OriginalSource is not TextBox textBox
            || !comboBox.IsKeyboardFocusWithin
            || textBox.SelectionLength > 0)
        {
            return;
        }

        var match = EditorLookupTypeAhead.FindUniqueCompletion(
            viewModel.ComposerLookupValues,
            textBox.Text);

        if (match is null
            || string.Equals(match.DisplayValue, textBox.Text, StringComparison.CurrentCulture))
        {
            return;
        }

        updatingComposerLookupText = true;
        textBox.Text = match.DisplayValue;
        comboBox.Text = match.DisplayValue;
        comboBox.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
        textBox.CaretIndex = textBox.Text.Length;
        updatingComposerLookupText = false;
    }

    private void OnPerformedByTextChanged(object sender, TextChangedEventArgs e)
    {
        if (updatingPerformedByText || sender is not TextBox textBox || !textBox.IsKeyboardFocusWithin)
        {
            return;
        }

        TryCompleteCurrentPerformerLine(textBox);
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
        var key = e.Key switch
        {
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.System => e.SystemKey,
            _ => e.Key
        };

        return key is Key.Enter or Key.Return;
    }

    private static bool IsEscapeKey(KeyEventArgs e)
    {
        var key = e.Key switch
        {
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.System => e.SystemKey,
            _ => e.Key
        };

        return key == Key.Escape;
    }

    private static bool IsComboBoxDropDownOpen(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ComboBox { IsDropDownOpen: true })
            {
                return true;
            }

            source = GetParent(source);
        }

        return false;
    }

    private static DependencyObject? GetParent(DependencyObject source)
    {
        return source is Visual
            ? VisualTreeHelper.GetParent(source)
            : LogicalTreeHelper.GetParent(source);
    }

    private void TryCompleteCurrentPerformerLine(TextBox textBox)
    {
        if (textBox.SelectionLength > 0 || viewModel.PerformerLookupValues.Count == 0)
        {
            return;
        }

        var text = textBox.Text;
        var caretIndex = textBox.CaretIndex;
        var lineStart = text.LastIndexOfAny(new[] { '\r', '\n' }, Math.Max(0, caretIndex - 1));
        lineStart = lineStart < 0 ? 0 : lineStart + 1;
        var lineEnd = text.IndexOfAny(new[] { '\r', '\n' }, caretIndex);
        lineEnd = lineEnd < 0 ? text.Length : lineEnd;

        if (caretIndex != lineEnd)
        {
            return;
        }

        var typedValue = text[lineStart..caretIndex];

        if (string.IsNullOrWhiteSpace(typedValue))
        {
            return;
        }

        var match = viewModel.PerformerLookupValues.FirstOrDefault(value =>
            value.StartsWith(typedValue, true, CultureInfo.CurrentCulture));

        if (string.IsNullOrWhiteSpace(match) || string.Equals(match, typedValue, StringComparison.CurrentCulture))
        {
            return;
        }

        updatingPerformedByText = true;
        textBox.Text = text[..lineStart] + match + text[lineEnd..];
        textBox.CaretIndex = caretIndex;
        textBox.Select(caretIndex, match.Length - typedValue.Length);
        updatingPerformedByText = false;
    }

    private static void InsertLineBreak(TextBox textBox)
    {
        var selectionStart = textBox.SelectionStart;
        textBox.SelectedText = Environment.NewLine;
        textBox.CaretIndex = selectionStart + Environment.NewLine.Length;
    }
}
