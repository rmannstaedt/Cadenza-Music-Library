using FluentAssertions;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Infrastructure.Filesystem;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Tests;

public sealed class DefaultMusicPlayerTests
{
    [Fact]
    public async Task Player_service_shell_opens_one_unicode_physical_file_without_process_arguments()
    {
        using var temp = new TemporaryDirectory();
        var file = Path.Combine(temp.Path, "Rún & O'Connor – prøve.flac");
        await File.WriteAllTextAsync(file, "test", TestContext.Current.CancellationToken);
        var launcher = new RecordingProcessLauncher();
        var service = new DefaultMusicPlayerService(launcher);

        var result = await service.PlayFileAsync(file, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        result.Message.Should().Contain("Windows default music player");
        launcher.Requests.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ExternalProcessRequest(file, [], ExternalProcessLaunchMode.ShellOpen));
    }

    [Fact]
    public async Task Player_service_reports_missing_target_without_launching()
    {
        using var temp = new TemporaryDirectory();
        var launcher = new RecordingProcessLauncher();
        var service = new DefaultMusicPlayerService(launcher);

        var result = await service.PlayFileAsync(
            Path.Combine(temp.Path, "missing.flac"),
            TestContext.Current.CancellationToken);

        result.FailureReason.Should().Be(AudioPlaybackFailureReason.TargetMissing);
        launcher.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Player_service_explains_how_to_recover_when_windows_cannot_open_flac()
    {
        using var temp = new TemporaryDirectory();
        var file = Path.Combine(temp.Path, "unassociated.flac");
        await File.WriteAllTextAsync(file, "test", TestContext.Current.CancellationToken);
        var launcher = new RecordingProcessLauncher(
            new ExternalProcessLaunchResult(false, "No application is associated."));
        var service = new DefaultMusicPlayerService(launcher);

        var result = await service.PlayFileAsync(file, TestContext.Current.CancellationToken);

        result.FailureReason.Should().Be(AudioPlaybackFailureReason.LaunchFailed);
        result.Message.Should().Contain("default app for FLAC files");
        result.Message.Should().Contain("No application is associated.");
    }

    [Fact]
    public void Folder_tree_playback_is_only_for_one_retained_physical_file_and_never_runs_on_selection()
    {
        var player = new RecordingAudioPlayer();
        var pane = new FolderTreePaneViewModel(
            "test", "Test", "Test", "root",
            (_, _) => Task.CompletedTask,
            _ => { }, _ => { }, (_, _, _) => { },
            externalAudioPlayerService: player);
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
        pane.PlayInMusicPlayerCommand.CanExecute(null).Should().BeTrue();
        pane.PlayInMusicPlayerCommand.Execute(null);
        SpinWait.SpinUntil(() => player.Files.Count == 1, TimeSpan.FromSeconds(1)).Should().BeTrue();

        pane.SetSelectedRows([folderRow]);
        pane.PlayInMusicPlayerCommand.CanExecute(null).Should().BeFalse(
            "a disc folder is not an eligible physical-file playback target");
    }

    private sealed class RecordingProcessLauncher(
        ExternalProcessLaunchResult? result = null) : IExternalProcessLauncher
    {
        public List<ExternalProcessRequest> Requests { get; } = [];

        public Task<ExternalProcessLaunchResult> LaunchAsync(
            ExternalProcessRequest request,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(result ?? new ExternalProcessLaunchResult(true));
        }
    }

    private sealed class RecordingAudioPlayer : IExternalAudioPlayerService
    {
        public List<string> Files { get; } = [];

        public Task<AudioPlaybackResult> PlayFileAsync(
            string physicalFilePath,
            CancellationToken cancellationToken = default)
        {
            Files.Add(physicalFilePath);
            return Task.FromResult(AudioPlaybackResult.Success("played"));
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "MusicLibraryDefaultPlayerTests",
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
