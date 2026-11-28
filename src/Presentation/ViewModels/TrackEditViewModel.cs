using Cadenza.Application.Models;

namespace Cadenza.Presentation.ViewModels;

// Wraps a track draft and translates between stored performer credits and editable lines.
public sealed class TrackEditViewModel : ModelBackedViewModel<TrackEditorModel>
{
    private string? performedByText;

    // Formats persisted performer credits for the multiline editor control.
    public TrackEditViewModel(TrackEditorModel model)
        : base(model)
    {
        performedByText = SemicolonSeparatedToLines(model.PerformedBy);
    }

    public int Id => Model.Id;

    public int DiscId => Model.DiscId;

    public string Genre
    {
        get => Model.Genre;
        set => SetModelProperty(Model.Genre, value, newValue => Model.Genre = newValue);
    }

    public string Composer
    {
        get => Model.Composer;
        set => SetModelProperty(Model.Composer, value, newValue => Model.Composer = newValue);
    }

    public string? Opus
    {
        get => Model.Opus;
        set => SetModelProperty(Model.Opus, value, newValue => Model.Opus = newValue);
    }

    public string Title
    {
        get => Model.Title;
        set => SetModelProperty(Model.Title, value, newValue => Model.Title = newValue);
    }

    public string? Conductor
    {
        get => Model.Conductor;
        set => SetModelProperty(Model.Conductor, value, newValue => Model.Conductor = newValue);
    }

    public string? Orchestra
    {
        get => Model.Orchestra;
        set => SetModelProperty(Model.Orchestra, value, newValue => Model.Orchestra = newValue);
    }

    public string? PerformedBy
    {
        get => performedByText;
        set => SetProperty(ref performedByText, value);
    }

    public string NotesMarkdown
    {
        get => Model.NotesMarkdown;
        set => SetModelProperty(Model.NotesMarkdown, value, newValue => Model.NotesMarkdown = newValue);
    }

    // Builds the save payload and converts performer lines back to the catalog representation.
    public TrackEditorModel ToModel()
    {
        return new TrackEditorModel
        {
            Id = Model.Id,
            DiscId = Model.DiscId,
            Genre = Model.Genre,
            Composer = Model.Composer,
            Opus = Model.Opus,
            Title = Model.Title,
            Conductor = Model.Conductor,
            Orchestra = Model.Orchestra,
            PerformedBy = LinesToSemicolonSeparated(performedByText),
            NotesMarkdown = Model.NotesMarkdown
        };
    }

    private static string? SemicolonSeparatedToLines(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return string.Join(
            Environment.NewLine,
            SplitPerformerValues(value));
    }

    private static string? LinesToSemicolonSeparated(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return string.Join("; ", SplitPerformerValues(value));
    }

    private static IEnumerable<string> SplitPerformerValues(string value)
    {
        return value.Split(
            new[] { ';', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
