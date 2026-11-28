using System.Collections.ObjectModel;
using Cadenza.Application.Models;

namespace Cadenza.Presentation.ViewModels;

// Wraps a disc draft for editing and keeps text and metadata choices in sync with the saved model.
public sealed class DiscEditViewModel : ModelBackedViewModel<DiscEditorModel>
{
    private string discIndexText;

    // Initializes the editable number text and child track drafts from the loaded disc.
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

    public string Media
    {
        get => Model.Media;
        set
        {
            if (!SetModelProperty(Model.Media, value, newValue => Model.Media = newValue))
            {
                return;
            }

            if (!HasAudioFormatMetadata)
            {
                FileFormat = string.Empty;
            }

            OnPropertyChanged(nameof(HasAudioFormatMetadata));
            OnPropertyChanged(nameof(IsLosslessAudioFormat));
            OnPropertyChanged(nameof(IsLossyAudioFormat));
            OnPropertyChanged(nameof(HasSelectedAudioFormat));
        }
    }

    public bool HasAudioFormatMetadata =>
        string.Equals(Media, "file", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Media, "blu-ray", StringComparison.OrdinalIgnoreCase);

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

    public string? FiledUnder
    {
        get => Model.FiledUnder;
        set => SetModelProperty(Model.FiledUnder, value, newValue => Model.FiledUnder = newValue);
    }

    public string FileFormat
    {
        get => Model.FileFormat;
        set
        {
            value ??= string.Empty;

            if (!SetModelProperty(Model.FileFormat, value, newValue => Model.FileFormat = newValue))
            {
                return;
            }

            if (IsLosslessAudioFormat)
            {
                FileCodec = null;
                FileBitRate = null;
            }
            else if (IsLossyAudioFormat)
            {
                FileBitDepth = null;
            }
            else
            {
                FileSampleRate = null;
                FileBitDepth = null;
                FileCodec = null;
                FileBitRate = null;
            }

            OnPropertyChanged(nameof(IsLosslessAudioFormat));
            OnPropertyChanged(nameof(IsLossyAudioFormat));
            OnPropertyChanged(nameof(HasSelectedAudioFormat));
        }
    }

    public bool IsLosslessAudioFormat => HasAudioFormatMetadata
        && string.Equals(FileFormat, "Lossless", StringComparison.OrdinalIgnoreCase);

    public bool IsLossyAudioFormat => HasAudioFormatMetadata
        && string.Equals(FileFormat, "Lossy", StringComparison.OrdinalIgnoreCase);

    public bool HasSelectedAudioFormat => IsLosslessAudioFormat || IsLossyAudioFormat;

    public string? FileSampleRate
    {
        get => Model.FileSampleRate;
        set => SetModelProperty(Model.FileSampleRate, value, newValue => Model.FileSampleRate = newValue);
    }

    public string? FileBitDepth
    {
        get => Model.FileBitDepth;
        set => SetModelProperty(Model.FileBitDepth, value, newValue => Model.FileBitDepth = newValue);
    }

    public string? FileCodec
    {
        get => Model.FileCodec;
        set => SetModelProperty(Model.FileCodec, value, newValue => Model.FileCodec = newValue);
    }

    public string? FileBitRate
    {
        get => Model.FileBitRate;
        set => SetModelProperty(Model.FileBitRate, value, newValue => Model.FileBitRate = newValue);
    }

    public string NotesMarkdown
    {
        get => Model.NotesMarkdown;
        set => SetModelProperty(Model.NotesMarkdown, value, newValue => Model.NotesMarkdown = newValue);
    }

    public ObservableCollection<TrackEditViewModel> Tracks { get; }

    // Creates the disc payload for an Application save using the current fields and draft tracks.
    public DiscEditorModel ToModel()
    {
        var result = new DiscEditorModel
        {
            Id = Model.Id,
            DiscIndex = Model.DiscIndex,
            Media = Model.Media,
            Title = Model.Title,
            Label = Model.Label,
            Quality = Model.Quality,
            FiledUnder = Model.FiledUnder,
            FileFormat = Model.FileFormat,
            FileSampleRate = Model.FileSampleRate,
            FileBitDepth = Model.FileBitDepth,
            FileCodec = Model.FileCodec,
            FileBitRate = Model.FileBitRate,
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
