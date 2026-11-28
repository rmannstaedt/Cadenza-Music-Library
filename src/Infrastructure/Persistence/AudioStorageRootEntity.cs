using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Persistence;

// Persists a stable tier and genre binding together with the scan history that drives availability.
public sealed class AudioStorageRootEntity
{
    public int Id { get; set; }

    public string Key { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string RootPath { get; set; } = string.Empty;

    public AudioStorageRootRole Role { get; set; }

    public int PreferencePriority { get; set; }

    public bool IsEnabled { get; set; } = true;

    public DateTime? LastSuccessfulScanUtc { get; set; }

    public DateTime? LastFailedScanUtc { get; set; }

    public ICollection<DiscFolderLocationEntity> DiscFolderLocations { get; } = [];

    internal AudioStorageRoot ToModel() => new(
        Key, DisplayName, RootPath, Role, PreferencePriority, LastSuccessfulScanUtc, LastFailedScanUtc);
}
