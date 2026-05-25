using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;

namespace MusicLibrary.Application.Services;

internal static class DiscEditorMapper
{
    public static DiscEditorModel ToEditorModel(Disc disc)
    {
        var model = new DiscEditorModel
        {
            Id = disc.Id,
            DiscIndex = disc.DiscIndex,
            Media = EnumDisplay.FromDiscMedia(disc.Media),
            Title = disc.Title,
            Label = disc.Label,
            Quality = EnumDisplay.FromDiscQuality(disc.Quality),
            FiledUnder = disc.FiledUnder,
            FileFormat = EnumDisplay.FromDiscFileFormat(disc.FileFormat),
            FileSampleRate = disc.FileSampleRate,
            FileBitDepth = disc.FileBitDepth,
            FileCodec = disc.FileCodec,
            FileBitRate = disc.FileBitRate,
            NotesMarkdown = disc.NotesMarkdown
        };

        foreach (var track in disc.Tracks.OrderBy(track => track.Id))
        {
            model.Tracks.Add(new TrackEditorModel
            {
                Id = track.Id,
                DiscId = track.DiscId,
                Genre = EnumDisplay.FromTrackGenre(track.Genre),
                Composer = track.Composer,
                Opus = track.Opus,
                Title = track.Title,
                Conductor = track.Conductor,
                Orchestra = track.Orchestra,
                PerformedBy = track.PerformedBy,
                NotesMarkdown = track.NotesMarkdown
            });
        }

        return model;
    }

    public static Disc ToDomain(DiscEditorModel model)
    {
        var disc = new Disc
        {
            Id = model.Id,
            DiscIndex = model.DiscIndex,
            Media = EnumDisplay.ToDiscMedia(model.Media),
            Title = model.Title,
            Label = model.Label,
            Quality = EnumDisplay.ToDiscQuality(model.Quality),
            FiledUnder = model.FiledUnder,
            FileFormat = EnumDisplay.ToDiscFileFormat(model.FileFormat),
            FileSampleRate = model.FileSampleRate,
            FileBitDepth = model.FileBitDepth,
            FileCodec = model.FileCodec,
            FileBitRate = model.FileBitRate,
            NotesMarkdown = model.NotesMarkdown
        };

        NormalizeFileMetadata(disc);

        foreach (var trackModel in model.Tracks)
        {
            disc.Tracks.Add(new Track
            {
                Id = trackModel.Id,
                DiscId = trackModel.DiscId,
                Genre = EnumDisplay.ToTrackGenre(trackModel.Genre),
                Composer = trackModel.Composer,
                Opus = trackModel.Opus,
                Title = trackModel.Title,
                Conductor = trackModel.Conductor,
                Orchestra = trackModel.Orchestra,
                PerformedBy = trackModel.PerformedBy,
                NotesMarkdown = trackModel.NotesMarkdown
            });
        }

        return disc;
    }

    public static Track ToDomainTrack(TrackEditorModel model)
    {
        return new Track
        {
            Id = model.Id,
            DiscId = model.DiscId,
            Genre = EnumDisplay.ToTrackGenre(model.Genre),
            Composer = model.Composer,
            Opus = model.Opus,
            Title = model.Title,
            Conductor = model.Conductor,
            Orchestra = model.Orchestra,
            PerformedBy = model.PerformedBy,
            NotesMarkdown = model.NotesMarkdown
        };
    }

    private static void NormalizeFileMetadata(Disc disc)
    {
        if (disc.Media == MusicLibrary.Domain.Enums.DiscMedia.File)
        {
            if (disc.FileFormat == MusicLibrary.Domain.Enums.DiscFileFormat.Lossless)
            {
                disc.FileCodec = null;
                disc.FileBitRate = null;
            }
            else if (disc.FileFormat == MusicLibrary.Domain.Enums.DiscFileFormat.Lossy)
            {
                disc.FileBitDepth = null;
            }

            return;
        }

        disc.FileFormat = MusicLibrary.Domain.Enums.DiscFileFormat.Unknown;
        disc.FileSampleRate = null;
        disc.FileBitDepth = null;
        disc.FileCodec = null;
        disc.FileBitRate = null;
    }
}
