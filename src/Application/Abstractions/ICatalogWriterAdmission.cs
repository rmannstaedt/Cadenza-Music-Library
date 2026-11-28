namespace Cadenza.Application.Abstractions;

// Establishes catalog ownership before an interactive or maintenance writer runs.
public interface ICatalogWriterAdmission
{
    // Establishes or verifies the current profile's write authority before durable operations start.
    Task ClaimOrVerifyAsync(CancellationToken cancellationToken = default);

    // A background worker can use an existing claim but cannot establish one.
    Task VerifyExistingAsync(CancellationToken cancellationToken = default);
}

// Carries a startup refusal that the interactive host can present to the owner.
public sealed class CatalogWriterAdmissionException(string message, Exception? innerException = null)
    : InvalidOperationException(message, innerException)
{
}
