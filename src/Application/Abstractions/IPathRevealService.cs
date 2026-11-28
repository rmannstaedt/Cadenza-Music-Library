using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Defines the explicit handoff to the workstation's file manager for a catalog target.
public interface IPathRevealService
{
    // Reveals the requested folder or the containing directory of a selected file.
    Task<PathRevealResult> RevealAsync(
        PathRevealTarget target,
        CancellationToken cancellationToken = default);
}
