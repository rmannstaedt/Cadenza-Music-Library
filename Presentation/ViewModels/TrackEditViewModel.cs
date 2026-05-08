using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class TrackEditViewModel : ObservableObject
{
    private readonly TrackEditorModel model;

    public TrackEditViewModel(TrackEditorModel model)
    {
        this.model = model;
    }

    public int Id => model.Id;

    public int DiscId => model.DiscId;

    public string Genre
    {
        get => model.Genre;
        set
        {
            if (model.Genre != value)
            {
                model.Genre = value;
                OnPropertyChanged();
            }
        }
    }

    public string Composer
    {
        get => model.Composer;
        set
        {
            if (model.Composer != value)
            {
                model.Composer = value;
                OnPropertyChanged();
            }
        }
    }

    public string? Opus
    {
        get => model.Opus;
        set
        {
            if (model.Opus != value)
            {
                model.Opus = value;
                OnPropertyChanged();
            }
        }
    }

    public string Title
    {
        get => model.Title;
        set
        {
            if (model.Title != value)
            {
                model.Title = value;
                OnPropertyChanged();
            }
        }
    }

    public string? Conductor
    {
        get => model.Conductor;
        set
        {
            if (model.Conductor != value)
            {
                model.Conductor = value;
                OnPropertyChanged();
            }
        }
    }

    public string? Orchestra
    {
        get => model.Orchestra;
        set
        {
            if (model.Orchestra != value)
            {
                model.Orchestra = value;
                OnPropertyChanged();
            }
        }
    }

    public string? Artist
    {
        get => model.Artist;
        set
        {
            if (model.Artist != value)
            {
                model.Artist = value;
                OnPropertyChanged();
            }
        }
    }

    public string? FiledUnder
    {
        get => model.FiledUnder;
        set
        {
            if (model.FiledUnder != value)
            {
                model.FiledUnder = value;
                OnPropertyChanged();
            }
        }
    }

    public string? PerformedBy
    {
        get => model.PerformedBy;
        set
        {
            if (model.PerformedBy != value)
            {
                model.PerformedBy = value;
                OnPropertyChanged();
            }
        }
    }

    public string NotesMarkdown
    {
        get => model.NotesMarkdown;
        set
        {
            if (model.NotesMarkdown != value)
            {
                model.NotesMarkdown = value;
                OnPropertyChanged();
            }
        }
    }

    public TrackEditorModel ToModel()
    {
        return new TrackEditorModel
        {
            Id = model.Id,
            DiscId = model.DiscId,
            Genre = model.Genre,
            Composer = model.Composer,
            Opus = model.Opus,
            Title = model.Title,
            Conductor = model.Conductor,
            Orchestra = model.Orchestra,
            Artist = model.Artist,
            FiledUnder = model.FiledUnder,
            PerformedBy = model.PerformedBy,
            NotesMarkdown = model.NotesMarkdown
        };
    }
}
