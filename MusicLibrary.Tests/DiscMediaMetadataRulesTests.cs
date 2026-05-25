using FluentAssertions;
using MusicLibrary.Application.Services;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Tests;

public sealed class DiscMediaMetadataRulesTests
{
    [Fact]
    public void NormalizeFileMetadata_clears_file_fields_for_non_file_media()
    {
        var disc = new Disc
        {
            Media = DiscMedia.CD,
            FileFormat = DiscFileFormat.Lossless,
            FileSampleRate = "96 kHz",
            FileBitDepth = "24 bit",
            FileCodec = "FLAC",
            FileBitRate = "500+ kbps"
        };

        DiscMediaMetadataRules.NormalizeFileMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Unknown);
        disc.FileSampleRate.Should().BeNull();
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();
    }

    [Fact]
    public void NormalizeFileMetadata_clears_lossy_only_fields_for_lossless_file_media()
    {
        var disc = new Disc
        {
            Media = DiscMedia.File,
            FileFormat = DiscFileFormat.Lossless,
            FileBitDepth = "24 bit",
            FileCodec = "Opus",
            FileBitRate = "320 kbps"
        };

        DiscMediaMetadataRules.NormalizeFileMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Lossless);
        disc.FileBitDepth.Should().Be("24 bit");
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();
    }

    [Fact]
    public void NormalizeFileMetadata_clears_lossless_only_fields_for_lossy_file_media()
    {
        var disc = new Disc
        {
            Media = DiscMedia.File,
            FileFormat = DiscFileFormat.Lossy,
            FileBitDepth = "24 bit",
            FileCodec = "Opus",
            FileBitRate = "320 kbps"
        };

        DiscMediaMetadataRules.NormalizeFileMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Lossy);
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec.Should().Be("Opus");
        disc.FileBitRate.Should().Be("320 kbps");
    }

    [Fact]
    public void NormalizeFileMetadata_defaults_unknown_file_format_only_when_requested()
    {
        var disc = new Disc
        {
            Media = DiscMedia.File,
            FileFormat = DiscFileFormat.Unknown,
            FileBitDepth = "24 bit",
            FileCodec = "Opus",
            FileBitRate = "320 kbps"
        };

        DiscMediaMetadataRules.NormalizeFileMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Unknown);
        disc.FileBitDepth.Should().Be("24 bit");
        disc.FileCodec.Should().Be("Opus");
        disc.FileBitRate.Should().Be("320 kbps");

        DiscMediaMetadataRules.NormalizeFileMetadata(
            disc,
            defaultUnknownFileFormatToLossless: true);

        disc.FileFormat.Should().Be(DiscFileFormat.Lossless);
        disc.FileBitDepth.Should().Be("24 bit");
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();
    }
}
