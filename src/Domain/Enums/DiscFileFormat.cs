namespace Cadenza.Domain.Enums;

// Distinguishes lossless and lossy disc audio so the editor can apply the appropriate metadata fields.
public enum DiscFileFormat
{
    Unknown = 0,
    Lossless = 1,
    Lossy = 2
}
