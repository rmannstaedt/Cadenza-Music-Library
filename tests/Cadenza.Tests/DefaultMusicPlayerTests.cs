using System.Diagnostics;
using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Checks the Windows playback handoff, current associations, long-path handling, and view command behavior.
public sealed class DefaultMusicPlayerTests
{
    [Fact]
    public async Task Windows_launcher_accepts_a_shell_handoff_without_a_new_process_wrapper()
    {
        ProcessStartInfo? capturedStartInfo = null;
        var launcher = new WindowsExternalProcessLauncher(startInfo =>
        {
            capturedStartInfo = startInfo;
            return null;
        });

        var result = await launcher.LaunchAsync(
            new ExternalProcessRequest(
                @"C:\Music\Rún & O'Connor – prøve.flac",
                [],
                ExternalProcessLaunchMode.ShellOpen),
            TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        capturedStartInfo.Should().NotBeNull();
        capturedStartInfo!.UseShellExecute.Should().BeTrue();
        capturedStartInfo.FileName.Should().Be(@"C:\Music\Rún & O'Connor – prøve.flac");
        capturedStartInfo.ArgumentList.Should().BeEmpty();
    }

    [Fact]
    public async Task Windows_launcher_requires_a_process_wrapper_for_a_direct_launch()
    {
        ProcessStartInfo? capturedStartInfo = null;
        var launcher = new WindowsExternalProcessLauncher(startInfo =>
        {
            capturedStartInfo = startInfo;
            return null;
        });

        var result = await launcher.LaunchAsync(
            new ExternalProcessRequest(
                "tool.exe",
                [@"C:\Music\Disc #0001"],
                ExternalProcessLaunchMode.Direct),
            TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeFalse();
        result.FailureMessage.Should().Be("Windows did not start the requested process.");
        capturedStartInfo.Should().NotBeNull();
        capturedStartInfo!.UseShellExecute.Should().BeFalse();
        capturedStartInfo.ArgumentList.Should().Equal(@"C:\Music\Disc #0001");
    }

    [Fact]
    public async Task Windows_launcher_rejects_shell_arguments_before_starting_a_process()
    {
        var startAttempts = 0;
        var launcher = new WindowsExternalProcessLauncher(_ =>
        {
            startAttempts++;
            return null;
        });

        var result = await launcher.LaunchAsync(
            new ExternalProcessRequest(
                @"C:\Music\file.flac",
                ["unexpected"],
                ExternalProcessLaunchMode.ShellOpen),
            TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeFalse();
        result.FailureMessage.Should().Be("Shell-open requests cannot contain process arguments.");
        startAttempts.Should().Be(0);
    }

    [Fact]
    public async Task Player_service_shell_opens_one_unicode_physical_file_without_process_arguments()
    {
        using var temp = new TemporaryDirectory();
        var file = Path.Combine(temp.Path, "Rún & O'Connor – prøve.flac");
        await File.WriteAllTextAsync(file, "test", TestContext.Current.CancellationToken);
        var launcher = new RecordingProcessLauncher();
        var resolver = new RecordingFileAssociationExecutableResolver();
        var service = new DefaultMusicPlayerService(launcher, resolver);

        var result = await service.PlayFileAsync(file, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        result.Message.Should().Contain("Windows default music player");
        launcher.Requests.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ExternalProcessRequest(file, [], ExternalProcessLaunchMode.ShellOpen));
        resolver.Extensions.Should().BeEmpty();
    }

    [Fact]
    public async Task Player_service_reports_missing_target_without_launching()
    {
        using var temp = new TemporaryDirectory();
        var launcher = new RecordingProcessLauncher();
        var resolver = new RecordingFileAssociationExecutableResolver();
        var service = new DefaultMusicPlayerService(launcher, resolver);

        var result = await service.PlayFileAsync(
            Path.Combine(temp.Path, "missing.flac"),
            TestContext.Current.CancellationToken);

        result.FailureReason.Should().Be(AudioPlaybackFailureReason.TargetMissing);
        launcher.Requests.Should().BeEmpty();
        resolver.Extensions.Should().BeEmpty();
    }

    [Fact]
    public async Task Player_service_explains_how_to_recover_when_windows_cannot_open_flac()
    {
        using var temp = new TemporaryDirectory();
        var file = Path.Combine(temp.Path, "unassociated.flac");
        await File.WriteAllTextAsync(file, "test", TestContext.Current.CancellationToken);
        var launcher = new RecordingProcessLauncher(
            new ExternalProcessLaunchResult(false, "No application is associated."));
        var resolver = new RecordingFileAssociationExecutableResolver();
        var service = new DefaultMusicPlayerService(launcher, resolver);

        var result = await service.PlayFileAsync(file, TestContext.Current.CancellationToken);

        result.FailureReason.Should().Be(AudioPlaybackFailureReason.LaunchFailed);
        result.Message.Should().Contain("default app for FLAC files");
        result.Message.Should().Contain("No application is associated.");
    }

    [Fact]
    public async Task Player_service_keeps_259_character_path_on_the_existing_shell_handoff()
    {
        var path = CreatePathWithLength(259);
        var launcher = new RecordingProcessLauncher();
        var resolver = new RecordingFileAssociationExecutableResolver(@"C:\Player.exe");
        var service = new DefaultMusicPlayerService(launcher, resolver, _ => true);

        var result = await service.PlayFileAsync(path, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        launcher.Requests.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ExternalProcessRequest(path, [], ExternalProcessLaunchMode.ShellOpen));
        resolver.Extensions.Should().BeEmpty();
    }

    [Fact]
    public async Task Player_service_launches_260_character_path_directly_as_one_exact_argument()
    {
        var path = CreatePathWithLength(260);
        var launcher = new RecordingProcessLauncher();
        var resolver = new RecordingFileAssociationExecutableResolver(@"C:\Player.exe");
        var service = new DefaultMusicPlayerService(launcher, resolver, _ => true);

        var result = await service.PlayFileAsync(path, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        result.Message.Should().Contain("long-path");
        resolver.Extensions.Should().Equal(".flac");
        launcher.Requests.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ExternalProcessRequest(
                @"C:\Player.exe",
                [path],
                ExternalProcessLaunchMode.Direct));
    }

    [Fact]
    public async Task Player_service_reports_when_long_path_association_has_no_executable()
    {
        var path = CreatePathWithLength(300);
        var launcher = new RecordingProcessLauncher();
        var resolver = new RecordingFileAssociationExecutableResolver();
        var service = new DefaultMusicPlayerService(launcher, resolver, _ => true);

        var result = await service.PlayFileAsync(path, TestContext.Current.CancellationToken);

        result.FailureReason.Should().Be(AudioPlaybackFailureReason.LaunchFailed);
        result.Message.Should().Contain("did not expose an executable");
        resolver.Extensions.Should().Equal(".flac");
        launcher.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Player_service_contains_long_path_direct_launch_failure()
    {
        var path = CreatePathWithLength(300);
        var launcher = new RecordingProcessLauncher(
            new ExternalProcessLaunchResult(false, "Player rejected the request."));
        var resolver = new RecordingFileAssociationExecutableResolver(@"C:\Player.exe");
        var service = new DefaultMusicPlayerService(launcher, resolver, _ => true);

        var result = await service.PlayFileAsync(path, TestContext.Current.CancellationToken);

        result.FailureReason.Should().Be(AudioPlaybackFailureReason.LaunchFailed);
        result.Message.Should().Contain("Player rejected the request.");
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
        TestWait.Until(() => player.Files.Count == 1, timeout: TimeSpan.FromSeconds(1));

        pane.SetSelectedRows([folderRow]);
        pane.PlayInMusicPlayerCommand.CanExecute(null).Should().BeFalse(
            "a disc folder is not an eligible physical-file playback target");
    }

    // Records the platform launch request and returns the chosen fixture outcome.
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

    // Captures the exact physical file playback requested so tests can compare selected targets.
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

    private static string CreatePathWithLength(int length)
    {
        const string prefix = @"F:\Music\";
        const string extension = ".flac";
        const string fillPattern = "Rún & O'Connor – prøve; ";
        var fillLength = length - prefix.Length - extension.Length;
        fillLength.Should().BeGreaterThan(0);
        var fill = string.Concat(
            Enumerable.Repeat(fillPattern, (fillLength / fillPattern.Length) + 1));
        return $"{prefix}{fill[..fillLength]}{extension}";
    }

    // Records extension lookups and supplies the associated executable used by the fixture.
    private sealed class RecordingFileAssociationExecutableResolver(
        string? executablePath = null) : IFileAssociationExecutableResolver
    {
        public List<string> Extensions { get; } = [];

        public string? ResolveExecutable(string fileExtension)
        {
            Extensions.Add(fileExtension);
            return executablePath;
        }
    }

    // Owns the temporary file paths needed to test actual target-existence checks.
    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "CadenzaDefaultPlayerTests",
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
