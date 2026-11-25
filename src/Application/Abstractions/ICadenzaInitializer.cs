using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

// Provides the host with one entry point for preparing the database and its effective storage bindings.
public interface ICadenzaInitializer
{
    // Prepares the catalog before the host opens the workspace and returns startup outcomes the UI may need to show.
    Task<CadenzaInitializationResult> InitializeAsync(CancellationToken cancellationToken = default);
}

// Carries the verified storage outcome and any replacement result from catalog initialization back to the host.
public sealed record CadenzaInitializationResult(AudioStorageApplyResult? Storage, CadenzaReplacementResult? Replacement);
