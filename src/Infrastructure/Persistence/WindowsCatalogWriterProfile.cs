using Cadenza.Application.Abstractions;

namespace Cadenza.Infrastructure.Persistence;

// Persists the workstation's writer identity separately from roaming app settings.
public sealed class WindowsCatalogWriterProfile(string coordinationDirectory)
{
    private readonly string identityPath = Path.Combine(coordinationDirectory, "catalog-writer-id");

    // Returns the existing workstation identity or creates it for an interactive writer.
    public Task<Guid> GetOrCreateAsync(CancellationToken cancellationToken = default) =>
        ReadAsync(createIfMissing: true, cancellationToken);

    // Reads the admitted profile's identity without creating one for a child worker.
    public Task<Guid> ReadExistingAsync(CancellationToken cancellationToken = default) =>
        ReadAsync(createIfMissing: false, cancellationToken);

    private async Task<Guid> ReadAsync(bool createIfMissing, CancellationToken cancellationToken)
    {
        try
        {
            if (createIfMissing)
            {
                await EnsureIdentityFileAsync(cancellationToken);
            }

            var savedIdentity = await File.ReadAllTextAsync(identityPath, cancellationToken);
            if (!Guid.TryParseExact(savedIdentity, "D", out var identity) || identity == Guid.Empty)
            {
                throw new CatalogWriterAdmissionException(
                    "Cadenza's local catalog writer identity is invalid. Restore the original identity file before reopening this catalog.");
            }

            return identity;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new CatalogWriterAdmissionException(
                "There is no Cadenza writer profile on this workstation. Open the catalog interactively before starting a scan.",
                exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CatalogWriterAdmissionException(
                "Cadenza could not access its catalog writer identity. Check access to the local Windows profile and retry.",
                exception);
        }
    }

    private async Task EnsureIdentityFileAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(coordinationDirectory);
        if (!File.Exists(identityPath))
        {
            var pendingPath = Path.Combine(coordinationDirectory, $"{Guid.NewGuid():N}.tmp");
            try
            {
                await File.WriteAllTextAsync(pendingPath, Guid.NewGuid().ToString("D"), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                // Publish the stable identity atomically so concurrent launches adopt the same value.
                File.Move(pendingPath, identityPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(identityPath))
            {
                // Another process in this profile published the identity first.
            }
            finally
            {
                File.Delete(pendingPath);
            }
        }
    }
}
