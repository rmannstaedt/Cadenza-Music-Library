using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using FluentAssertions;

namespace Cadenza.Tests;

// Checks the compiled About dialog and the license supplied to both of its distribution surfaces.
public sealed class AboutWindowTests
{
    [Fact]
    public void About_exposes_the_bundled_license_through_an_invokable_link()
    {
        var packagedLicense = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cadenza-LICENSE.txt"));

        WpfTestThread.RunWithDispatcher(async () =>
        {
            var window = new AboutWindow("2.7.0", "Copyright notice");
            try
            {
                var licenseLink = (Hyperlink)window.FindName("LicenseLink");
                var licenseText = (TextBox)window.FindName("LicenseTextBox");
                var version = (TextBlock)window.FindName("VersionText");
                var copyright = (TextBlock)window.FindName("CopyrightText");

                version.Text.Should().Be("Version 2.7.0");
                copyright.Text.Should().Be("Copyright notice");
                licenseLink.Focusable.Should().BeTrue();
                licenseText.Visibility.Should().Be(Visibility.Collapsed);
                licenseText.IsReadOnly.Should().BeTrue();

                var peer = new HyperlinkAutomationPeer(licenseLink);
                peer.GetAutomationControlType().Should().Be(AutomationControlType.Hyperlink);
                var invoke = Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke));
                invoke.Invoke();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

                licenseText.Visibility.Should().Be(Visibility.Visible);
                licenseText.Text.Should().Be(packagedLicense).And.StartWith("MIT License");
            }
            finally
            {
                window.Close();
            }
        });
    }
}
