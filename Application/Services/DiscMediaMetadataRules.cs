using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

/// <summary>
/// Applies catalog rules for disc-level audio-format metadata.
/// </summary>
public static class DiscMediaMetadataRules
{
    public static bool SupportsAudioFormatMetadata(DiscMedia media)
    {
        return media is DiscMedia.File or DiscMedia.BluRay;
    }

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
