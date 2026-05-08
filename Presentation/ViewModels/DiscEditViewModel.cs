using System.Collections.ObjectModel;
using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class DiscEditViewModel : ObservableObject
{
    private readonly DiscEditorModel model;

    public DiscEditViewModel(DiscEditorModel model)
    {
        this.model = model;
        Tracks = new ObservableCollection<TrackEditViewModel>(
            model.Tracks.Select(track => new TrackEditViewModel(track)));
    }

    public int Id => model.Id;

    public int DiscIndex
    {
        get => model.DiscIndex;
        set
        {
            if (model.DiscIndex != value)
            {
                model.DiscIndex = value;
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

    public string Label
    {
        get => model.Label;
        set
        {
            if (model.Label != value)
            {
                model.Label = value;
                OnPropertyChanged();
            }
        }
    }

    public string Quality
    {
        get => model.Quality;
        set
        {
            if (model.Quality != value)
            {
                model.Quality = value;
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

    public ObservableCollection<TrackEditViewModel> Tracks { get; }

    public DiscEditorModel ToModel()
    {
        var result = new DiscEditorModel
        {
            Id = model.Id,
            DiscIndex = model.DiscIndex,
            Title = model.Title,
            Label = model.Label,
            Quality = model.Quality,
            NotesMarkdown = model.NotesMarkdown
        };

        foreach (var track in Tracks)
        {
            result.Tracks.Add(track.ToModel());
        }

        return result;
    }
}
