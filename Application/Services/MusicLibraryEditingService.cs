using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;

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

    private async Task<Domain.Entities.Disc> GetRequiredDiscAsync(
        int discId,
        CancellationToken cancellationToken)
    {
        return await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken)
            ?? throw new InvalidOperationException("The selected disc no longer exists.");
    }
}
