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
}
