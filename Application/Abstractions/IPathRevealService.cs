using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IPathRevealService
{
    Task<PathRevealResult> RevealAsync(
        PathRevealTarget target,
        CancellationToken cancellationToken = default);
}
