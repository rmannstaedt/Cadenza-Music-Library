using System.Collections.ObjectModel;
using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class DiscEditViewModel : ModelBackedViewModel<DiscEditorModel>
{
    private string discIndexText;

    public DiscEditViewModel(DiscEditorModel model)
        : base(model)
    {
        discIndexText = DiscIndexToText(model.DiscIndex);
        Tracks = new ObservableCollection<TrackEditViewModel>(
            model.Tracks.Select(track => new TrackEditViewModel(track)));
    }

    public int Id => Model.Id;

    public int DiscIndex
    {
        get => Model.DiscIndex;
        set
        {
            if (SetModelProperty(Model.DiscIndex, value, newValue => Model.DiscIndex = newValue))
            {
                DiscIndexText = DiscIndexToText(value);
            }
        }
    }

    public string DiscIndexText
    {
        get => discIndexText;
        set
        {
            if (!SetProperty(ref discIndexText, value))
            {
                return;
            }

            Model.DiscIndex = int.TryParse(value, out var parsedValue)
                ? parsedValue
                : 0;
            OnPropertyChanged(nameof(DiscIndex));
        }
    }

    public string Title
    {
        get => Model.Title;
        set => SetModelProperty(Model.Title, value, newValue => Model.Title = newValue);
    }

    public string Label
    {
        get => Model.Label;
        set => SetModelProperty(Model.Label, value, newValue => Model.Label = newValue);
    }

    public string Quality
    {
        get => Model.Quality;
        set => SetModelProperty(Model.Quality, value, newValue => Model.Quality = newValue);
    }

    public string NotesMarkdown
    {
        get => Model.NotesMarkdown;
        set => SetModelProperty(Model.NotesMarkdown, value, newValue => Model.NotesMarkdown = newValue);
    }

    public ObservableCollection<TrackEditViewModel> Tracks { get; }

    public DiscEditorModel ToModel()
    {
        var result = new DiscEditorModel
        {
            Id = Model.Id,
            DiscIndex = Model.DiscIndex,
            Title = Model.Title,
            Label = Model.Label,
            Quality = Model.Quality,
            NotesMarkdown = Model.NotesMarkdown
        };

        foreach (var track in Tracks)
        {
            result.Tracks.Add(track.ToModel());
        }

        return result;
    }

    private static string DiscIndexToText(int discIndex)
    {
        return discIndex > 0 ? discIndex.ToString() : string.Empty;
    }
}
