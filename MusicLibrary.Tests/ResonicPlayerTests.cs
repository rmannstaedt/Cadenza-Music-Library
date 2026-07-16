using FluentAssertions;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Infrastructure.Filesystem;
using MusicLibrary.Presentation.Services;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Tests;

public sealed class ResonicPlayerTests
{
    [Fact]
    public async Task Player_service_passes_one_unicode_physical_file_as_a_structured_argument()
    {
        using var temp = new TemporaryDirectory();
        var player = Path.Combine(temp.Path, "Resonic Beta.exe");
        var file = Path.Combine(temp.Path, "Rún & O'Connor – prøve.flac");
        await File.WriteAllTextAsync(player, "test", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(file, "test", TestContext.Current.CancellationToken);
        var launcher = new RecordingProcessLauncher();
        var service = new ResonicPlayerService(launcher);

        var result = await service.PlayFileAsync(player, file, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        launcher.Requests.Should().ContainSingle().Which
            .Should().BeEquivalentTo(new ExternalProcessRequest(player, [file]));
    }

    [Fact]
    public async Task Player_service_reports_configuration_and_missing_targets_without_launching()
    {
        using var temp = new TemporaryDirectory();
        var player = Path.Combine(temp.Path, "Resonic.exe");
        await File.WriteAllTextAsync(player, "test", TestContext.Current.CancellationToken);
        var launcher = new RecordingProcessLauncher();
        var service = new ResonicPlayerService(launcher);

        var unconfigured = await service.PlayFileAsync(
            null,
            Path.Combine(temp.Path, "missing.flac"),
            TestContext.Current.CancellationToken);
        var missingFile = await service.PlayFileAsync(
            player,
            Path.Combine(temp.Path, "missing.flac"),
            TestContext.Current.CancellationToken);

        unconfigured.FailureReason.Should().Be(AudioPlaybackFailureReason.PlayerNotConfigured);
        missingFile.FailureReason.Should().Be(AudioPlaybackFailureReason.TargetMissing);
        launcher.Requests.Should().BeEmpty();
    }

    [Fact]
    public void Settings_picker_persists_and_clear_removes_only_the_per_user_player_path()
    {
        var store = new MemoryUserSettingsStore
        {
            State = new StoredUiState { TextSizeOffset = 2 }
        };
        var settings = new ResonicPlayerSettingsViewModel(
            store,
            new StubPathPicker(@"C:\Program Files\Resonic\Resonic Beta.exe"));

        settings.SelectExecutableCommand.Execute(null);
        SpinWait.SpinUntil(() => settings.IsConfigured, TimeSpan.FromSeconds(1)).Should().BeTrue();

        settings.ExecutablePath.Should().Be(@"C:\Program Files\Resonic\Resonic Beta.exe");
        settings.MenuHeader.Should().Be("Resonic Player (Resonic Beta.exe)");
        store.State!.TextSizeOffset.Should().Be(2);
        store.State.ResonicPlayerExecutablePath.Should().Be(settings.ExecutablePath);

        settings.ClearExecutableCommand.Execute(null);

        settings.IsConfigured.Should().BeFalse();
        settings.MenuHeader.Should().Be("Resonic Player (not configured)");
        store.State.ResonicPlayerExecutablePath.Should().BeNull();
    }

    [Fact]
    public void Folder_tree_playback_is_only_for_one_physical_file_and_never_runs_on_selection()
    {
        var store = new MemoryUserSettingsStore
        {
            State = new StoredUiState { ResonicPlayerExecutablePath = @"C:\Resonic.exe" }
        };
        var settings = new ResonicPlayerSettingsViewModel(store, pathPicker: null);
        var player = new RecordingAudioPlayer();
        var pane = new FolderTreePaneViewModel(
            "test", "Test", "Test", "root",
            (_, _) => Task.CompletedTask,
            _ => { }, _ => { }, (_, _, _) => { },
            externalAudioPlayerService: player,
            resonicPlayerSettings: settings);
        var disc = new AudioDiscLocationObservation(
            "root", "Disc #0001", 1, null, AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known, 1, DateTime.UtcNow, DateTime.UtcNow);
        var location = new AudioFileLocationObservation(
            disc, "01 – file.flac", 1, AudioLocationStatus.Known, DateTime.UtcNow, DateTime.UtcNow);
        var fileRow = new FolderTreeRowViewModel(
            1, 1, 1, "Disc", "", "MUSIC", @"C:\Music\Disc #0001", location.RelativeFilePath,
            "known", location, "1: Disc", "Disc #0001", AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known);
        var folderRow = fileRow with { Location = null, PhysicalTrackIndex = null, FilePath = "(no FLAC files)" };
        pane.SetRows([fileRow, folderRow]);

        pane.SetSelectedRows([fileRow]);
        player.Files.Should().BeEmpty();
        pane.PlayInResonicCommand.CanExecute(null).Should().BeTrue();
        pane.PlayInResonicCommand.Execute(null);
        SpinWait.SpinUntil(() => player.Files.Count == 1, TimeSpan.FromSeconds(1)).Should().BeTrue();

        pane.SetSelectedRows([folderRow]);
        pane.PlayInResonicCommand.CanExecute(null).Should().BeFalse(
            "a disc folder is not a catalog-track or verified Resonic directory target");
    }

    private sealed class RecordingProcessLauncher : IExternalProcessLauncher
    {
        public List<ExternalProcessRequest> Requests { get; } = [];

        public Task<ExternalProcessLaunchResult> LaunchAsync(
            ExternalProcessRequest request,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(new ExternalProcessLaunchResult(true));
        }
    }

    private sealed class RecordingAudioPlayer : IExternalAudioPlayerService
    {
        public List<string> Files { get; } = [];

        public Task<AudioPlaybackResult> PlayFileAsync(
            string? executablePath,
            string physicalFilePath,
            CancellationToken cancellationToken = default)
        {
            Files.Add(physicalFilePath);
            return Task.FromResult(AudioPlaybackResult.Success("played"));
        }
    }

    private sealed class StubPathPicker(string path) : IResonicPlayerPathPicker
    {
        public Task<string?> SelectExecutableAsync(string? currentPath) => Task.FromResult<string?>(path);
    }

    private sealed class MemoryUserSettingsStore : IUserSettingsStore
    {
        public StoredUiState? State { get; set; }
        public Dictionary<string, Dictionary<string, System.Windows.Controls.DataGridLength>> LoadColumnWidths() => new();
        public void SaveColumnWidths(Dictionary<string, Dictionary<string, System.Windows.Controls.DataGridLength>> columnWidths) { }
        public StoredUiState? LoadUiState() => State;
        public void SaveUiState(StoredUiState state) => State = state;
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "MusicLibraryResonicTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
