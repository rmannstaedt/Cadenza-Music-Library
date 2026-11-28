using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Keeps disc audio metadata consistent with media and format across editing and imports.
/// <summary>
/// Applies catalog rules for disc-level audio-format metadata.
/// </summary>
public static class DiscMediaMetadataRules
{
    // Identifies the media for which the editor and persistence layer retain audio-format fields.
    public static bool SupportsAudioFormatMetadata(DiscMedia media)
    {
        return media is DiscMedia.File or DiscMedia.BluRay;
    }

    // Normalizes dependent fields against both media and encoding so partial editor or import data stays consistent.
    /// <summary>
    /// Clears audio-format metadata that is not valid for the disc media/format combination.
    /// </summary>
    public static void NormalizeAudioFormatMetadata(
        Disc disc,
        bool defaultUnknownFileFormatToLossless = false)
    {
        if (SupportsAudioFormatMetadata(disc.Media))
        {
            if (defaultUnknownFileFormatToLossless
                && disc.FileFormat == DiscFileFormat.Unknown)
            {
                disc.FileFormat = DiscFileFormat.Lossless;
            }

            if (disc.FileFormat == DiscFileFormat.Lossless)
            {
                disc.FileCodec = null;
                disc.FileBitRate = null;
            }
            else if (disc.FileFormat == DiscFileFormat.Lossy)
            {
                disc.FileBitDepth = null;
            }
            else
            {
                disc.FileSampleRate = null;
                disc.FileBitDepth = null;
                disc.FileCodec = null;
                disc.FileBitRate = null;
            }

            return;
        }

        disc.FileFormat = DiscFileFormat.Unknown;
        disc.FileSampleRate = null;
        disc.FileBitDepth = null;
        disc.FileCodec = null;
        disc.FileBitRate = null;
    }
}
