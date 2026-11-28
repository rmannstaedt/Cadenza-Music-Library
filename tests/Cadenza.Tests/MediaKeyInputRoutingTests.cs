using FluentAssertions;
using System.Windows.Input;

namespace Cadenza.Tests;

// Verifies that only the intended WPF and native play/pause inputs reach contextual playback.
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
    public void Native_route_accepts_only_the_play_pause_app_command()
    {
        var playPauseParameter = AppCommandParameter(MediaKeyInputRouting.MediaPlayPauseAppCommand);

        MediaKeyInputRouting.IsNativeMediaPlayPause(
            MediaKeyInputRouting.AppCommandWindowMessage,
            playPauseParameter).Should().BeTrue();
        MediaKeyInputRouting.IsNativeMediaPlayPause(
            message: 0,
            playPauseParameter).Should().BeFalse();
        MediaKeyInputRouting.IsNativeMediaPlayPause(
            MediaKeyInputRouting.AppCommandWindowMessage,
            AppCommandParameter(command: 13)).Should().BeFalse();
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
