using FluentAssertions;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Tests;

// Verifies which disc audio-format fields are retained or cleared for each medium and encoding.
public sealed class DiscMediaMetadataRulesTests
{
    [Fact]
    public void NormalizeAudioFormatMetadata_clears_audio_fields_for_cd_media()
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

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Unknown);
        disc.FileSampleRate.Should().BeNull();
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();
    }

    [Fact]
    public void NormalizeAudioFormatMetadata_clears_lossy_only_fields_for_lossless_file_media()
    {
        var disc = new Disc
        {
            Media = DiscMedia.File,
            FileFormat = DiscFileFormat.Lossless,
            FileBitDepth = "24 bit",
            FileCodec = "Opus",
            FileBitRate = "320 kbps"
        };

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Lossless);
        disc.FileBitDepth.Should().Be("24 bit");
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();
    }

    [Fact]
    public void NormalizeAudioFormatMetadata_clears_lossless_only_fields_for_lossy_file_media()
    {
        var disc = new Disc
        {
            Media = DiscMedia.File,
            FileFormat = DiscFileFormat.Lossy,
            FileBitDepth = "24 bit",
            FileCodec = "Opus",
            FileBitRate = "320 kbps"
        };

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Lossy);
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec.Should().Be("Opus");
        disc.FileBitRate.Should().Be("320 kbps");
    }

    [Fact]
    public void NormalizeAudioFormatMetadata_defaults_unknown_file_format_only_when_requested()
    {
        var disc = new Disc
        {
            Media = DiscMedia.File,
            FileFormat = DiscFileFormat.Unknown,
            FileBitDepth = "24 bit",
            FileCodec = "Opus",
            FileBitRate = "320 kbps"
        };

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Unknown);
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();

        disc.FileBitDepth = "24 bit";
        disc.FileCodec = "Opus";
        disc.FileBitRate = "320 kbps";

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(
            disc,
            defaultUnknownFileFormatToLossless: true);

        disc.FileFormat.Should().Be(DiscFileFormat.Lossless);
        disc.FileBitDepth.Should().Be("24 bit");
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();
    }

    [Fact]
    public void NormalizeAudioFormatMetadata_retains_lossless_blu_ray_metadata()
    {
        var disc = new Disc
        {
            Media = DiscMedia.BluRay,
            FileFormat = DiscFileFormat.Lossless,
            FileSampleRate = "96 kHz",
            FileBitDepth = "24 bit",
            FileCodec = "Opus",
            FileBitRate = "320 kbps"
        };

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Lossless);
        disc.FileSampleRate.Should().Be("96 kHz");
        disc.FileBitDepth.Should().Be("24 bit");
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();
    }

    [Fact]
    public void NormalizeAudioFormatMetadata_retains_lossy_blu_ray_metadata()
    {
        var disc = new Disc
        {
            Media = DiscMedia.BluRay,
            FileFormat = DiscFileFormat.Lossy,
            FileSampleRate = "48 kHz",
            FileBitDepth = "24 bit",
            FileCodec = "<other>",
            FileBitRate = "500+ kbps"
        };

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);

        disc.FileFormat.Should().Be(DiscFileFormat.Lossy);
        disc.FileSampleRate.Should().Be("48 kHz");
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec.Should().Be("<other>");
        disc.FileBitRate.Should().Be("500+ kbps");
    }

    [Theory]
    [InlineData(DiscMedia.File, true)]
    [InlineData(DiscMedia.BluRay, true)]
    [InlineData(DiscMedia.CD, false)]
    [InlineData(DiscMedia.Unknown, false)]
    public void SupportsAudioFormatMetadata_identifies_capable_media(
        DiscMedia media,
        bool expected)
    {
        DiscMediaMetadataRules.SupportsAudioFormatMetadata(media).Should().Be(expected);
    }
}
