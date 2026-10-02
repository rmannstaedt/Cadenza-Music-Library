using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IPathRevealService
{
    Task<PathRevealResult> RevealAsync(
        PathRevealTarget target,
        CancellationToken cancellationToken = default);
}
