using System.Reflection;
using System.Windows;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Opens the WPF help and About surfaces requested by the workspace.
public sealed class WpfApplicationHelpActions : IApplicationHelpActions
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
