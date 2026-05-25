using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

/// <summary>
/// Applies catalog rules for disc-level file-audio metadata.
/// </summary>
public static class DiscMediaMetadataRules
{
    /// <summary>
    /// Clears file-only metadata that is not valid for the disc media/format combination.
    /// </summary>
    public static void NormalizeFileMetadata(
        Disc disc,
        bool defaultUnknownFileFormatToLossless = false)
    {
        if (disc.Media == DiscMedia.File)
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

            return;
        }

        disc.FileFormat = DiscFileFormat.Unknown;
        disc.FileSampleRate = null;
        disc.FileBitDepth = null;
        disc.FileCodec = null;
        disc.FileBitRate = null;
    }
}
