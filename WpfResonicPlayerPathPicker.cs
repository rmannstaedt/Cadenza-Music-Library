using Microsoft.Win32;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfResonicPlayerPathPicker : IResonicPlayerPathPicker
{
    public Task<string?> SelectExecutableAsync(string? currentPath)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Resonic Player",
            Filter = "Applications (*.exe)|*.exe",
            CheckFileExists = true,
            FileName = string.IsNullOrWhiteSpace(currentPath) ? string.Empty : currentPath
        };
        return Task.FromResult(dialog.ShowDialog() == true ? dialog.FileName : null);
    }
}
