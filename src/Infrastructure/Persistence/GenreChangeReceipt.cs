namespace Cadenza.Infrastructure.Persistence;

// Confirms a reviewed genre change if the caller could not observe its commit.
internal sealed class GenreChangeReceipt
{
    public Guid OperationId { get; init; }
    public string Signature { get; init; } = string.Empty;
}
