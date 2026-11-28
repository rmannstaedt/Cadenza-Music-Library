using System.Windows.Controls;
using System.Windows.Data;
using Cadenza.Application.Models;
using Cadenza.Presentation.ViewModels;
using System.Windows.Documents;
using System.Windows.Input;
using FluentAssertions;

namespace Cadenza.Tests;

// Exercises native WPF performer editing, including insertion, deletion, completion, and binding preservation.
public sealed class PerformerTextCompletionTests
{
    private const string Soprano = "Dame Margaret Price, soprano";
    private const string Baritone = "Alan Titus, bass-baritone";
    private const string Choir = "Philharmonischer Chor M\u00fcnchen";
    private static readonly string[] LookupValues = [Soprano, Baritone, Choir];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Deleting_selected_inherited_performers_preserves_the_remaining_line(bool useBackspace)
    {
        WpfTestThread.Run(() =>
        {
            var textBox = CreateTextBox($"{Soprano}\r\n{Baritone}\r\n{Choir}");
            textBox.Select(0, Soprano.Length + 2 + Baritone.Length);

            DeleteSelection(textBox, useBackspace);

            textBox.Text.Should().Be($"\r\n{Choir}");
            textBox.CaretIndex.Should().Be(0);
            textBox.SelectionLength.Should().Be(0);
        });
    }

    [Fact]
    public void Deleting_complete_first_lines_preserves_the_following_performer()
    {
        WpfTestThread.Run(() =>
        {
            var textBox = CreateTextBox($"{Soprano}\r\n{Baritone}\r\n{Choir}");
            textBox.Select(0, Soprano.Length + 2 + Baritone.Length + 2);

            DeleteSelection(textBox);

            textBox.Text.Should().Be(Choir);
        });
    }

    [Fact]
    public void Deleting_a_selected_performer_suffix_does_not_complete_it_again()
    {
        WpfTestThread.Run(() =>
        {
            var textBox = CreateTextBox(Soprano);
            textBox.Select(4, Soprano.Length - 4);

            DeleteSelection(textBox);

            textBox.Text.Should().Be("Dame");
            textBox.CaretIndex.Should().Be(4);
        });
    }

    [Fact]
    public void Deleting_part_of_a_performer_without_a_selection_does_not_complete_it_again()
    {
        WpfTestThread.Run(() =>
        {
            var textBox = CreateTextBox(Soprano);
            textBox.CaretIndex = Soprano.Length;

            EditingCommands.Backspace.Execute(null, textBox);

            textBox.Text.Should().Be(Soprano[..^1]);
        });
    }

    [Fact]
    public void Deleting_all_inherited_performers_leaves_an_empty_field()
    {
        WpfTestThread.Run(() =>
        {
            var textBox = CreateTextBox($"{Soprano}\r\n{Baritone}\r\n{Choir}");
            textBox.SelectAll();

            DeleteSelection(textBox);

            textBox.Text.Should().BeEmpty();
        });
    }

    [Fact]
    public void Typing_a_performer_prefix_completes_only_the_current_line_and_selects_the_suffix()
    {
        WpfTestThread.Run(() =>
        {
            var textBox = CreateTextBox($"{Choir}\r\n");
            textBox.CaretIndex = textBox.Text.Length;

            TypeText(textBox, "Da");

            textBox.Text.Should().Be($"{Choir}\r\n{Soprano}");
            textBox.SelectedText.Should().Be(Soprano[2..]);
            textBox.SelectionStart.Should().Be(Choir.Length + 2 + 2);
        });
    }

    [Fact]
    public void Editing_in_the_middle_of_a_line_keeps_the_users_text()
    {
        WpfTestThread.Run(() =>
        {
            var textBox = CreateTextBox(Soprano);
            textBox.CaretIndex = 4;

            TypeText(textBox, " test");

            textBox.Text.Should().Be("Dame test Margaret Price, soprano");
            textBox.SelectionLength.Should().Be(0);
        });
    }

    [Fact]
    public void A_leading_line_break_with_the_caret_at_zero_has_no_completion_prefix()
    {
        WpfTestThread.Run(() =>
        {
            var textBox = CreateTextBox(string.Empty);

            textBox.Text = $"\r\n{Choir}";

            textBox.Text.Should().Be($"\r\n{Choir}");
            textBox.CaretIndex.Should().Be(0);
        });
    }

    [Fact]
    public void Completion_preserves_the_track_binding_and_edits_to_other_lines()
    {
        WpfTestThread.Run(() =>
        {
            var track = new TrackEditViewModel(
                new TrackEditorModel { PerformedBy = Choir });
            var textBox = new TextBox { AcceptsReturn = true };
            BindingOperations.SetBinding(
                textBox,
                TextBox.TextProperty,
                new Binding(nameof(track.PerformedBy))
                {
                    Source = track,
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });
            var completion = new PerformerTextCompletion();
            textBox.TextChanged += (_, args) => completion.OnTextChanged(textBox, args, LookupValues);
            textBox.CaretIndex = textBox.Text.Length;
            textBox.SelectedText = "\r\n";
            textBox.CaretIndex = textBox.Text.Length;

            TypeText(textBox, "Da");

            textBox.Text.Should().Be($"{Choir}\r\n{Soprano}");
            track.ToModel().PerformedBy.Should().Be($"{Choir}; {Soprano}");
            BindingOperations.IsDataBound(textBox, TextBox.TextProperty).Should().BeTrue();

            textBox.Select(Choir.Length + 2 + 4, Soprano.Length - 4);
            DeleteSelection(textBox);
            track.ToModel().PerformedBy.Should().Be($"{Choir}; Dame");
        });
    }

    [Fact]
    public void A_culturally_matching_shorter_name_does_not_create_a_negative_selection_length()
    {
        WpfTestThread.Run(() =>
        {
            var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new("da-DK");
                const string typedText = "d\u00ad";
                "D".StartsWith(typedText, true, System.Globalization.CultureInfo.CurrentCulture)
                    .Should().BeTrue();
                var textBox = new TextBox();
                var completion = new PerformerTextCompletion();
                textBox.TextChanged += (_, args) => completion.OnTextChanged(textBox, args, ["D"]);

                TypeText(textBox, typedText);

                textBox.Text.Should().Be(typedText);
                textBox.SelectionLength.Should().Be(0);
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = previousCulture;
            }
        });
    }

    private static TextBox CreateTextBox(string text)
    {
        var textBox = new TextBox { AcceptsReturn = true, Text = text };
        var completion = new PerformerTextCompletion();
        textBox.TextChanged += (_, args) => completion.OnTextChanged(textBox, args, LookupValues);
        return textBox;
    }

    private static void TypeText(TextBox textBox, string text)
    {
        var composition = new TextComposition(InputManager.Current, textBox, text);
        textBox.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition)
        {
            RoutedEvent = TextCompositionManager.TextInputEvent
        });
    }

    private static void DeleteSelection(TextBox textBox, bool useBackspace = false)
    {
        var command = useBackspace ? EditingCommands.Backspace : EditingCommands.Delete;
        command.CanExecute(null, textBox).Should().BeTrue();
        command.Execute(null, textBox);
    }
}
