namespace Cadenza.Domain.Enums;

// Identifies the disc medium so the catalog can apply format-specific audio metadata rules.
public enum DiscMedia
{
    Unknown = 0,
    CD = 1,
    BluRay = 2,
    File = 3
}
