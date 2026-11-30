using System.IO;
using System.Reflection;
using System.Windows;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Opens the installed guide and the workspace's Quick Reference and About windows.
public sealed class WpfApplicationHelpActions(IExternalProcessLauncher processLauncher) : IApplicationHelpActions
{
    private QuickReferenceWindow? quickReferenceWindow;

    // Keeps one modeless Quick Reference window and returns focus to it when reopened.
    public Task ShowQuickReferenceAsync()
    {
        if (quickReferenceWindow is not null)
        {
            if (quickReferenceWindow.WindowState == WindowState.Minimized)
            {
                quickReferenceWindow.WindowState = WindowState.Normal;
            }

            quickReferenceWindow.Activate();
            return Task.CompletedTask;
        }

        var window = new QuickReferenceWindow
        {
            Owner = System.Windows.Application.Current.MainWindow
        };
        window.Closed += OnQuickReferenceWindowClosed;
        quickReferenceWindow = window;
        window.Show();
        window.Activate();
        return Task.CompletedTask;
    }

    // Uses the executable's directory so the PDF is found from shortcuts and published builds.
    public async Task OpenUserGuideAsync()
    {
        var guidePath = Path.Combine(AppContext.BaseDirectory, "Documentation", "Cadenza-User-Guide-Illustrated.pdf");
        var message = "Cadenza couldn't find the bundled user guide. Run the installer again to restore it.";
        if (File.Exists(guidePath))
        {
            var result = await processLauncher.LaunchAsync(
                new ExternalProcessRequest(guidePath, [], ExternalProcessLaunchMode.ShellOpen));
            if (result.Succeeded)
            {
                return;
            }

            message = "Windows couldn't open the user guide. Check the Windows default app for PDF files, or open this file in a PDF reader.";
        }

        MessageBox.Show(
            System.Windows.Application.Current.MainWindow,
            $"{message}\n\n{guidePath}",
            "Cadenza User Guide",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    // Shows the running assembly's version and application information in About.
    public Task ShowAboutAsync()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(App).Assembly;
        var version = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";
        var copyright = assembly
            .GetCustomAttribute<AssemblyCopyrightAttribute>()?
            .Copyright
            ?? string.Empty;

        MessageBox.Show(
            $"Cadenza\n\nVersion {version}\n{copyright}",
            "About Cadenza",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
        return Task.CompletedTask;
    }

    private void OnQuickReferenceWindowClosed(object? sender, EventArgs e)
    {
        if (sender is QuickReferenceWindow window)
        {
            window.Closed -= OnQuickReferenceWindowClosed;
        }

        quickReferenceWindow = null;
    }
}
