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
            Title = disc.Title,
            Label = disc.Label,
            Quality = EnumDisplay.FromDiscQuality(disc.Quality),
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
                Artist = track.Artist,
                FiledUnder = track.FiledUnder,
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
            Title = model.Title,
            Label = model.Label,
            Quality = EnumDisplay.ToDiscQuality(model.Quality),
            NotesMarkdown = model.NotesMarkdown
        };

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
                Artist = trackModel.Artist,
                FiledUnder = trackModel.FiledUnder,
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
            Artist = model.Artist,
            FiledUnder = model.FiledUnder,
            PerformedBy = model.PerformedBy,
            NotesMarkdown = model.NotesMarkdown
        };
    }
}
