using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioFolderTransformationInspector
{
    Task<IReadOnlyCollection<AudioFolderTransformationInspection>> InspectAsync(
        IReadOnlyCollection<AudioFolderTransformationInspectionRequest> requests,
        CancellationToken cancellationToken = default);
}
