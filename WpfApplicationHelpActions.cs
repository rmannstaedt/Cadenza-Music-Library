using System.Reflection;
using System.Windows;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfApplicationHelpActions : IApplicationHelpActions
{
    private QuickReferenceWindow? quickReferenceWindow;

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
            $"Music Library\n\nVersion {version}\n{copyright}",
            "About Music Library",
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
