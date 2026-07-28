using FluentAssertions;
using System.Windows.Input;

namespace MusicLibrary.Tests;

public sealed class MediaKeyInputRoutingTests
{
    [Fact]
    public void Standard_route_accepts_only_unmodified_wpf_play_pause_when_alternate_is_off()
    {
        MediaKeyInputRouting.IsStandardMediaPlayPause(
            Key.MediaPlayPause,
            ModifierKeys.None,
            useAlternateHandling: false).Should().BeTrue();
        MediaKeyInputRouting.IsStandardMediaPlayPause(
            Key.MediaPlayPause,
            ModifierKeys.Control,
            useAlternateHandling: false).Should().BeFalse();
        MediaKeyInputRouting.IsStandardMediaPlayPause(
            Key.MediaPlayPause,
            ModifierKeys.None,
            useAlternateHandling: true).Should().BeFalse();
        MediaKeyInputRouting.IsStandardMediaPlayPause(
            Key.P,
            ModifierKeys.None,
            useAlternateHandling: false).Should().BeFalse();
    }

    [Fact]
    public void Alternate_route_accepts_only_native_play_pause_when_alternate_is_on()
    {
        var playPauseParameter = AppCommandParameter(MediaKeyInputRouting.MediaPlayPauseAppCommand);

        MediaKeyInputRouting.IsAlternateMediaPlayPause(
            MediaKeyInputRouting.AppCommandWindowMessage,
            playPauseParameter,
            useAlternateHandling: true).Should().BeTrue();
        MediaKeyInputRouting.IsAlternateMediaPlayPause(
            MediaKeyInputRouting.AppCommandWindowMessage,
            playPauseParameter,
            useAlternateHandling: false).Should().BeFalse();
        MediaKeyInputRouting.IsAlternateMediaPlayPause(
            message: 0,
            playPauseParameter,
            useAlternateHandling: true).Should().BeFalse();
        MediaKeyInputRouting.IsAlternateMediaPlayPause(
            MediaKeyInputRouting.AppCommandWindowMessage,
            AppCommandParameter(command: 13),
            useAlternateHandling: true).Should().BeFalse();
    }

    [Fact]
    public void Native_decoder_ignores_device_flags_and_low_word_data()
    {
        const long deviceFlags = 0x1000;
        const long lowWordData = 0xBEEF;
        var longParameter = new IntPtr(
            ((deviceFlags | MediaKeyInputRouting.MediaPlayPauseAppCommand) << 16)
            | lowWordData);

        MediaKeyInputRouting.DecodeAppCommand(longParameter)
            .Should().Be(MediaKeyInputRouting.MediaPlayPauseAppCommand);
    }

    private static IntPtr AppCommandParameter(int command)
    {
        return new IntPtr((long)command << 16);
    }
}
