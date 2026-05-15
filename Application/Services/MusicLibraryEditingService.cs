using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

public sealed class MusicLibraryEditingService : IMusicLibraryEditingService
{
    private readonly IDiscRepository discRepository;

    public MusicLibraryEditingService(IDiscRepository discRepository)
    {
        this.discRepository = discRepository;
    }

    public async Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        var disc = await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken);
        return disc is null ? null : DiscEditorMapper.ToEditorModel(disc);
    }

    public async Task<EditorLookupModel> GetEditorLookupsAsync(
        string? genre,
        CancellationToken cancellationToken = default)
    {
        var discs = await discRepository.GetDiscsWithTracksAsync(null, cancellationToken);
        var tracks = FilterTracksByGenre(discs.SelectMany(disc => disc.Tracks), genre).ToArray();

        return new EditorLookupModel(
            DistinctKnownValues(tracks.Select(track => track.Composer)),
            DistinctKnownValues(tracks.Select(track => track.Conductor)),
            DistinctKnownValues(tracks.Select(track => track.Orchestra)),
            DistinctKnownValues(tracks.SelectMany(track => SplitPerformers(track.PerformedBy))),
            DistinctKnownValues(discs.Select(disc => disc.Label)));
    }

    public async Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default)
    {
        MusicLibraryValidation.Validate(disc);

        if (await discRepository.DiscIndexExistsAsync(disc.DiscIndex, disc.Id, cancellationToken))
        {
            throw new MusicLibraryValidationException(new[] { "Disc id must be unique." });
        }

        await discRepository.UpdateDiscAsync(DiscEditorMapper.ToDomain(disc), cancellationToken);
    }

    public async Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default)
    {
        disc.DiscIndex = await discRepository.GetNextDiscIndexAsync(cancellationToken);
        MusicLibraryValidation.Validate(disc);

        var savedDisc = await discRepository.AddDiscAsync(DiscEditorMapper.ToDomain(disc), cancellationToken);
        var savedTrack = savedDisc.Tracks.Single();
        return new SavedTrackIdentity(savedDisc.Id, savedTrack.Id);
    }

    public async Task<SavedTrackIdentity> AddTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var disc = await GetRequiredDiscAsync(discId, cancellationToken);
        var validationModel = DiscEditorMapper.ToEditorModel(disc);
        validationModel.Tracks.Clear();
        validationModel.Tracks.Add(track);
        MusicLibraryValidation.Validate(validationModel);

        var savedTrack = await discRepository.AddTrackAsync(
            discId,
            DiscEditorMapper.ToDomainTrack(track),
            cancellationToken);

        return new SavedTrackIdentity(discId, savedTrack.Id);
    }

    public async Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var validationModel = CreateSingleTrackValidationModel(disc, track);
        MusicLibraryValidation.Validate(validationModel);
        await EnsureDiscIndexIsUniqueAsync(disc, cancellationToken);

        await discRepository.UpdateDiscAsync(DiscEditorMapper.ToDomain(disc), cancellationToken);
        var savedTrack = await discRepository.AddTrackAsync(
            disc.Id,
            DiscEditorMapper.ToDomainTrack(track),
            cancellationToken);

        return new SavedTrackIdentity(disc.Id, savedTrack.Id);
    }

    public async Task<SavedTrackIdentity> UpdateTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var disc = await GetRequiredDiscAsync(discId, cancellationToken);
        var validationModel = DiscEditorMapper.ToEditorModel(disc);
        validationModel.Tracks.Clear();
        validationModel.Tracks.Add(track);
        MusicLibraryValidation.Validate(validationModel);

        var savedTrack = await discRepository.UpdateTrackAsync(
            discId,
            DiscEditorMapper.ToDomainTrack(track),
            cancellationToken);

        return new SavedTrackIdentity(discId, savedTrack.Id);
    }

    public async Task<SavedTrackIdentity> UpdateDiscAndTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var saveModel = ReplaceTrack(disc, track);
        MusicLibraryValidation.Validate(saveModel);
        await EnsureDiscIndexIsUniqueAsync(saveModel, cancellationToken);

        await discRepository.UpdateDiscAsync(DiscEditorMapper.ToDomain(saveModel), cancellationToken);
        return new SavedTrackIdentity(saveModel.Id, track.Id);
    }

    private async Task<Domain.Entities.Disc> GetRequiredDiscAsync(
        int discId,
        CancellationToken cancellationToken)
    {
        return await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken)
            ?? throw new InvalidOperationException("The selected disc no longer exists.");
    }

    private async Task EnsureDiscIndexIsUniqueAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken)
    {
        if (await discRepository.DiscIndexExistsAsync(disc.DiscIndex, disc.Id, cancellationToken))
        {
            throw new MusicLibraryValidationException(new[] { "Disc id must be unique." });
        }
    }

    private static DiscEditorModel CreateSingleTrackValidationModel(
        DiscEditorModel disc,
        TrackEditorModel track)
    {
        var validationModel = CloneDiscWithoutTracks(disc);
        validationModel.Tracks.Add(CloneTrack(track));
        return validationModel;
    }

    private static DiscEditorModel ReplaceTrack(
        DiscEditorModel disc,
        TrackEditorModel track)
    {
        var saveModel = CloneDiscWithoutTracks(disc);

        foreach (var existingTrack in disc.Tracks)
        {
            saveModel.Tracks.Add(existingTrack.Id == track.Id
                ? CloneTrack(track)
                : CloneTrack(existingTrack));
        }

        return saveModel;
    }

    private static DiscEditorModel CloneDiscWithoutTracks(DiscEditorModel disc)
    {
        return new DiscEditorModel
        {
            Id = disc.Id,
            DiscIndex = disc.DiscIndex,
            Title = disc.Title,
            Label = disc.Label,
            Quality = disc.Quality,
            NotesMarkdown = disc.NotesMarkdown
        };
    }

    private static TrackEditorModel CloneTrack(TrackEditorModel track)
    {
        return new TrackEditorModel
        {
            Id = track.Id,
            DiscId = track.DiscId,
            Genre = track.Genre,
            Composer = track.Composer,
            Opus = track.Opus,
            Title = track.Title,
            Conductor = track.Conductor,
            Orchestra = track.Orchestra,
            FiledUnder = track.FiledUnder,
            PerformedBy = track.PerformedBy,
            NotesMarkdown = track.NotesMarkdown
        };
    }

    private static IEnumerable<Track> FilterTracksByGenre(
        IEnumerable<Track> tracks,
        string? genre)
    {
        return Enum.TryParse<TrackGenre>(genre, ignoreCase: true, out var parsedGenre)
            && parsedGenre != TrackGenre.Unknown
            ? tracks.Where(track => track.Genre == parsedGenre)
            : tracks;
    }

    private static IReadOnlyCollection<string> DistinctKnownValues(IEnumerable<string?> values)
    {
        return values
            .Select(value => value?.Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase)
            .ToArray()!;
    }

    private static IEnumerable<string> SplitPerformers(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? Array.Empty<string>()
            : value.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
