using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class TrackEditViewModel : ModelBackedViewModel<TrackEditorModel>
{
    public TrackEditViewModel(TrackEditorModel model)
        : base(model)
    {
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

    public string? Artist
    {
        get => Model.Artist;
        set => SetModelProperty(Model.Artist, value, newValue => Model.Artist = newValue);
    }

    public string? FiledUnder
    {
        get => Model.FiledUnder;
        set => SetModelProperty(Model.FiledUnder, value, newValue => Model.FiledUnder = newValue);
    }

    public string? PerformedBy
    {
        get => Model.PerformedBy;
        set => SetModelProperty(Model.PerformedBy, value, newValue => Model.PerformedBy = newValue);
    }

    public string NotesMarkdown
    {
        get => Model.NotesMarkdown;
        set => SetModelProperty(Model.NotesMarkdown, value, newValue => Model.NotesMarkdown = newValue);
    }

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
            Artist = Model.Artist,
            FiledUnder = Model.FiledUnder,
            PerformedBy = Model.PerformedBy,
            NotesMarkdown = Model.NotesMarkdown
        };
    }
}
