using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

public interface ICadenzaInitializer
{
    Task<CadenzaInitializationResult> InitializeAsync(CancellationToken cancellationToken = default);
}

public sealed record CadenzaInitializationResult(AudioStorageApplyResult? Storage, CadenzaReplacementResult? Replacement);
