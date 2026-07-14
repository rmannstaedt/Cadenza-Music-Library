using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IAudioFolderTransformationInspector
{
    Task<IReadOnlyCollection<AudioFolderTransformationInspection>> InspectAsync(
        IReadOnlyCollection<AudioFolderTransformationInspectionRequest> requests,
        CancellationToken cancellationToken = default);
}
