using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Persistence;

// Persists one planned move and inventory evidence so recovery can verify both physical names.
public sealed class AudioFolderOperationEntryEntity
{
    public long Id { get; set; }

    public Guid AudioFolderOperationId { get; set; }

    public AudioFolderOperationEntity AudioFolderOperation { get; set; } = null!;

    public string EntryId { get; set; } = string.Empty;

    public int Sequence { get; set; }

    public string RootKey { get; set; } = string.Empty;

    public int? CatalogDiscId { get; set; }

    public int ObservedDiscIndex { get; set; }

    public string SourceRelativePath { get; set; } = string.Empty;

    public string TargetRelativePath { get; set; } = string.Empty;

    public string SourcePath { get; set; } = string.Empty;

    public string TargetPath { get; set; } = string.Empty;

    public AudioFolderNamingFormat TargetNamingFormat { get; set; }

    public string InventoryFingerprint { get; set; } = string.Empty;

    public string PhysicalFilePathsJson { get; set; } = "[]";

    public AudioFolderOperationEntryState State { get; set; }

    public DateTime? StartedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public string? Error { get; set; }

    public bool Recovered { get; set; }
}
