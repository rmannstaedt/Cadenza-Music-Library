using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Persistence;

// Persists the rename batch and its lifecycle so startup can recover an interrupted operation.
public sealed class AudioFolderOperationEntity
{
    public Guid Id { get; set; }

    public Guid PlanId { get; set; }

    public Guid? ReverseOfOperationId { get; set; }

    public AudioFolderTransformationTarget Target { get; set; }

    public AudioFolderOperationState State { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? StartedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public string? Error { get; set; }

    public ICollection<AudioFolderOperationEntryEntity> Entries { get; } = [];
}
