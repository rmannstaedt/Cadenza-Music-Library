using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using FluentAssertions;

namespace Cadenza.Tests;

public sealed class WindowCaptionTests
{
    [Fact]
    public void Native_caption_accepts_both_palette_colours_and_a_reset_to_the_system_default()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return;
        }

        WpfTestThread.Run(() =>
        {
            const string activeBrush = "Cadenza.ActiveCaptionBrush";
            const string inactiveBrush = "Cadenza.InactiveCaptionBrush";
            var window = new Window();
            try
            {
                var palette = (ResourceDictionary)System.Windows.Application.LoadComponent(
                    new Uri("/Cadenza;component/Themes/CadenzaPalette.xaml", UriKind.Relative));
                window.Resources.MergedDictionaries.Add(palette);
                window.SetResourceReference(WindowCaption.BackgroundProperty, inactiveBrush);
                var handle = new WindowInteropHelper(window).EnsureHandle();
                var inactive = ((SolidColorBrush)palette[inactiveBrush]).Color;
                var active = ((SolidColorBrush)palette[activeBrush]).Color;
                inactive.R.Should().BeGreaterThan(active.R);
                inactive.G.Should().BeGreaterThan(active.G);
                inactive.B.Should().BeGreaterThan(active.B);
                WindowCaption.GetBackground(window)!.Color.Should().Be(inactive);
                WindowCaption.TryApplyBackground(window, handle).Should().BeTrue();

                window.SetResourceReference(WindowCaption.BackgroundProperty, activeBrush);
                WindowCaption.GetBackground(window)!.Color.Should().Be(active);
                WindowCaption.TryApplyBackground(window, handle).Should().BeTrue();

                window.ClearValue(WindowCaption.BackgroundProperty);
                WindowCaption.GetBackground(window).Should().BeNull();
                WindowCaption.TryApplyBackground(window, handle).Should().BeTrue();
            }
            finally
            {
                window.Close();
            }
        });
    }
}
