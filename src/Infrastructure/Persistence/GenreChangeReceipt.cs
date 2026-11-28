using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Confirms a reviewed genre change if the caller could not observe its commit.
internal sealed class GenreChangeReceipt
{
    public Guid OperationId { get; init; }
    public string Signature { get; init; } = string.Empty;

    public static async Task<bool> IsConfirmedAsync(
        CadenzaDbContext context, Guid operationId, string expectedSignature, CancellationToken cancellationToken)
    {
        var signature = await context.GenreChangeReceipts.AsNoTracking()
            .Where(receipt => receipt.OperationId == operationId)
            .Select(receipt => receipt.Signature)
            .SingleOrDefaultAsync(cancellationToken);
        if (signature is not null && !string.Equals(signature, expectedSignature, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The saved genre operation belongs to another review.");
        }
        return signature is not null;
    }
}
