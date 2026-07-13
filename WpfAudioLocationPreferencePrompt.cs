using System.Windows;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfAudioLocationPreferencePrompt : IAudioLocationPreferencePrompt
{
    private readonly IAudioLocationSnapshot snapshot;

    public WpfAudioLocationPreferencePrompt(IAudioLocationSnapshot snapshot)
    {
        this.snapshot = snapshot;
    }

    public async Task<AudioTrackLocationObservation?> SelectPreferredAsync(
        AudioCatalogTrack track,
        IReadOnlyCollection<AudioTrackLocationObservation> candidates,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var roots = snapshot.Current.Roots.ToDictionary(
                root => root.Key,
                StringComparer.OrdinalIgnoreCase);
            var window = new AudioLocationPreferenceWindow(track, candidates, roots)
            {
                Owner = System.Windows.Application.Current.MainWindow
            };
            return window.ShowDialog() == true ? window.SelectedLocation : null;
        });
    }
}
