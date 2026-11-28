using Cadenza.Domain.Entities;

namespace Cadenza.Infrastructure.Persistence;

// Creates independent catalog graphs for retry attempts that require fresh EF tracking.
internal static class CatalogEntityCloner
{
    // Copies a disc with its fields and tracks so another attempt can stage the same catalog input.
    public static Disc CloneDisc(Disc source)
    {
        var clone = new Disc
        {
            Id = source.Id,
            PortableId = source.PortableId,
            DiscIndex = source.DiscIndex,
            Media = source.Media,
            Title = source.Title,
            Label = source.Label,
            Quality = source.Quality,
            FiledUnder = source.FiledUnder,
            FileFormat = source.FileFormat,
            FileSampleRate = source.FileSampleRate,
            FileBitDepth = source.FileBitDepth,
            FileCodec = source.FileCodec,
            FileBitRate = source.FileBitRate,
            NotesMarkdown = source.NotesMarkdown,
            LastModified = source.LastModified
        };

        foreach (var track in source.Tracks)
        {
            clone.Tracks.Add(CloneTrack(track));
        }

        return clone;
    }

    // Copies the track's portable identity, revision, and fields independently of EF navigation state.
    public static Track CloneTrack(Track source)
    {
        return new Track
        {
            Id = source.Id,
            PortableId = source.PortableId,
            TrackIndex = source.TrackIndex,
            DiscId = source.DiscId,
            Genre = source.Genre,
            Composer = source.Composer,
            Opus = source.Opus,
            Title = source.Title,
            Conductor = source.Conductor,
            Orchestra = source.Orchestra,
            PerformedBy = source.PerformedBy,
            NotesMarkdown = source.NotesMarkdown,
            LastModified = source.LastModified
        };
    }
}
