using System.Windows;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary;

public partial class AudioLocationPreferenceWindow : Window
{
    public AudioLocationPreferenceWindow(
        AudioCatalogTrack track,
        IReadOnlyCollection<AudioTrackLocationObservation> candidates,
        IReadOnlyDictionary<string, AudioStorageRoot> roots)
    {
        InitializeComponent();
        TrackText.Text = $"Disc {track.DiscIndex:D4}, track {track.TrackIndex}: {track.Title}";
        CandidatesList.ItemsSource = candidates.Select(candidate => new CandidateItem(
            candidate,
            $"{roots[candidate.DiscLocation.RootKey].RootPath}\\{candidate.DiscLocation.RelativeFolderPath}  |  {candidate.RelativeFilePath}"));
        CandidatesList.SelectedIndex = 0;
    }

    public AudioTrackLocationObservation? SelectedLocation =>
        (CandidatesList.SelectedItem as CandidateItem)?.Location;

    private void OnUseSelectedClick(object sender, RoutedEventArgs e)
    {
        DialogResult = SelectedLocation is not null;
    }

    private sealed record CandidateItem(
        AudioTrackLocationObservation Location,
        string DisplayText);
}
