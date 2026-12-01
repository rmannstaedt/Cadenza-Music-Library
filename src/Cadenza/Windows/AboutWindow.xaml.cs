using System.IO;
using System.Windows;

namespace Cadenza;

// Displays the running application details and the bundled license.
public partial class AboutWindow : Window
{
    public AboutWindow(string version, string copyright)
    {
        InitializeComponent();
        VersionText.Text = $"Version {version}";
        CopyrightText.Text = copyright;

        using var stream = typeof(AboutWindow).Assembly.GetManifestResourceStream("Cadenza.License")
            ?? throw new InvalidOperationException("The Cadenza license resource is missing.");
        using var reader = new StreamReader(stream);
        LicenseTextBox.Text = reader.ReadToEnd();
    }

    private void OnLicenseClick(object sender, RoutedEventArgs e)
    {
        LicenseTextBox.Visibility = Visibility.Visible;
        LicenseTextBox.Focus();
    }
}
