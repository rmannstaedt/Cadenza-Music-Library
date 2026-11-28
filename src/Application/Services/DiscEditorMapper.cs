using Cadenza.Application.Models;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Services;

// Converts between detached editor drafts and domain entities at the editor use-case boundary.
internal static class DiscEditorMapper
{
    // Builds a new draft with catalog labels and track fields for the editor.
    public static DiscEditorModel ToEditorModel(Disc disc, GenreCatalogSnapshot catalog)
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
            model.Tracks.Add(ToEditorTrack(track, catalog));
        }

        return model;
    }

    // Maps the disc draft and its tracks to a persistence input while retaining pending portable identities.
    public static Disc ToDomain(DiscEditorModel model, GenreCatalogSnapshot catalog)
    {
        var disc = new Disc
        {
            Id = model.Id,
            PortableId = model.InsertPortableId ?? Guid.NewGuid(),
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

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);

        foreach (var trackModel in model.Tracks)
        {
            disc.Tracks.Add(ToDomainTrack(trackModel, catalog));
        }

        return disc;
    }

    // Uses the current display label for a saved genre when making an editor draft.
    public static TrackEditorModel ToEditorTrack(Track track, GenreCatalogSnapshot catalog) => new()
    {
        Id = track.Id,
        DiscId = track.DiscId,
        Genre = catalog.Display(track.Genre),
        Composer = track.Composer,
        Opus = track.Opus,
        Title = track.Title,
        Conductor = track.Conductor,
        Orchestra = track.Orchestra,
        PerformedBy = track.PerformedBy,
        NotesMarkdown = track.NotesMarkdown
    };

    // Maps one draft to a catalog track and supplies its stable identity for insert reconciliation.
    public static Track ToDomainTrack(TrackEditorModel model, GenreCatalogSnapshot catalog)
    {
        return new Track
        {
            Id = model.Id,
            DiscId = model.DiscId,
            PortableId = model.InsertPortableId ?? Guid.NewGuid(),
            Genre = catalog.Resolve(model.Genre),
            Composer = model.Composer,
            Opus = model.Opus,
            Title = model.Title,
            Conductor = model.Conductor,
            Orchestra = model.Orchestra,
            PerformedBy = model.PerformedBy,
            NotesMarkdown = model.NotesMarkdown
        };
    }

}
