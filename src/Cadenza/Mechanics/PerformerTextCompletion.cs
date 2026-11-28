using System.Globalization;
using System.Windows.Controls;

namespace Cadenza;

// Applies performer completion only to valid user insertions in the bound WPF text box.
internal sealed class PerformerTextCompletion
{
    private bool updatingText;

    // Matches the current performer-line prefix and selects the completion suffix without replacing the binding.
    public void OnTextChanged(
        TextBox textBox,
        TextChangedEventArgs args,
        IReadOnlyCollection<string> lookupValues)
    {
        // Deletion and undo/redo must keep exactly the text the user chose.
        if (updatingText
            || args.UndoAction is UndoAction.Undo or UndoAction.Redo
            || !args.Changes.Any(change => change.AddedLength > 0)
            || textBox.SelectionLength > 0
            || lookupValues.Count == 0)
        {
            return;
        }

        var text = textBox.Text;
        var caretIndex = textBox.CaretIndex;
        if (caretIndex <= 0 || caretIndex > text.Length)
        {
            return;
        }

        // Search strictly before the caret; a leading newline is not a prefix.
        var lineStart = text.LastIndexOfAny(['\r', '\n'], caretIndex - 1);
        lineStart = lineStart < 0 ? 0 : lineStart + 1;
        var lineEnd = text.IndexOfAny(['\r', '\n'], caretIndex);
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

        var match = lookupValues.FirstOrDefault(value =>
            value.StartsWith(typedValue, true, CultureInfo.CurrentCulture));
        if (string.IsNullOrWhiteSpace(match)
            || match.Length < typedValue.Length
            || string.Equals(match, typedValue, StringComparison.CurrentCulture))
        {
            return;
        }

        updatingText = true;
        try
        {
            textBox.SetCurrentValue(TextBox.TextProperty, text[..lineStart] + match + text[lineEnd..]);
            textBox.Select(caretIndex, match.Length - typedValue.Length);
        }
        finally
        {
            updatingText = false;
        }
    }
}