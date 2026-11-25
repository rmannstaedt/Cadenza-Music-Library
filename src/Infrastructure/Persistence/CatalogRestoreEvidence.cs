namespace Cadenza.Infrastructure.Persistence;

// Records which original backup value or inventory object the recovery evidence describes.
internal enum CatalogRestoreEvidenceKind
{
    DiscField,
    TrackField,
    StorageRoot,
    DiscFolder,
    AudioFile
}

// Only values that cannot be faithfully stored as active catalog data are preserved here.
internal sealed class CatalogRestoreEvidence
{
    public long Id { get; set; }
    public CatalogRestoreEvidenceKind Kind { get; init; }
    public Guid? DiscPortableId { get; init; }
    public Guid? TrackPortableId { get; init; }
    public int? ObservedDiscIndex { get; init; }
    public string? Field { get; init; }
    public string? RootKey { get; init; }
    public string? RelativePath { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string OriginalJson { get; init; } = string.Empty;
    public string? StoredJson { get; init; }

    // Creates an untracked copy that can be staged for the current retry attempt.
    public CatalogRestoreEvidence Copy() => new()
    {
        Kind = Kind,
        DiscPortableId = DiscPortableId,
        TrackPortableId = TrackPortableId,
        ObservedDiscIndex = ObservedDiscIndex,
        Field = Field,
        RootKey = RootKey,
        RelativePath = RelativePath,
        Reason = Reason,
        OriginalJson = OriginalJson,
        StoredJson = StoredJson
    };
}
