using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Checks reveal choices and the Windows handoff for folder, file, and missing-location actions.
public sealed class PathRevealTests
{
    [Theory]
    [InlineData(AudioLocationStatus.Known, true)]
    [InlineData(AudioLocationStatus.Unverified, true)]
    [InlineData(AudioLocationStatus.Stale, true)]
    [InlineData(AudioLocationStatus.Unknown, false)]
    [InlineData(AudioLocationStatus.Missing, false)]
    [InlineData(AudioLocationStatus.Conflict, false)]
    [InlineData(AudioLocationStatus.Ambiguous, false)]
    [InlineData(AudioLocationStatus.Excluded, false)]
    [InlineData(AudioLocationStatus.UnavailableRoot, false)]
    public void Eligibility_is_truthful_without_probing_the_filesystem(AudioLocationStatus status, bool expected)
    {
        PathRevealEligibility.CanReveal(status).Should().Be(expected);
    }

    [Fact]
    public async Task Windows_service_shell_opens_unicode_folder_and_file_parent_without_arguments()
    {
        using var temp = new TemporaryDirectory();
        var folder = Path.Combine(temp.Path, "Rún & O'Connor");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "01 – prøve & test.flac");
        await File.WriteAllTextAsync(file, "test", TestContext.Current.CancellationToken);
        var launcher = new RecordingProcessLauncher();
        var service = new WindowsPathRevealService(launcher);

        var folderResult = await service.RevealAsync(
            new PathRevealTarget(folder, PathRevealTargetKind.Folder),
            TestContext.Current.CancellationToken);
        var fileResult = await service.RevealAsync(
            new PathRevealTarget(file, PathRevealTargetKind.File),
            TestContext.Current.CancellationToken);

        folderResult.Succeeded.Should().BeTrue();
        fileResult.Succeeded.Should().BeTrue();
        folderResult.Message.Should().Be("Opened the disc folder in the file manager");
        fileResult.Message.Should().Be("Opened the physical file's folder in the file manager");
        launcher.Requests.Should().HaveCount(2);
        launcher.Requests[0].Should().BeEquivalentTo(new ExternalProcessRequest(
            folder,
            [],
            ExternalProcessLaunchMode.ShellOpen));
        launcher.Requests[1].Should().BeEquivalentTo(new ExternalProcessRequest(
            folder,
            [],
            ExternalProcessLaunchMode.ShellOpen));
    }

    [Fact]
    public async Task User_guide_uses_the_packaged_pdf_and_windows_file_association()
    {
        var guide = Path.Combine(AppContext.BaseDirectory, "Documentation", "Cadenza-User-Guide-Illustrated.pdf");
        File.Exists(guide).Should().BeTrue("the application supplies the same help file to build output");
        var launcher = new RecordingProcessLauncher();

        await new WpfApplicationHelpActions(launcher).OpenUserGuideAsync();

        launcher.Requests.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ExternalProcessRequest(guide, [], ExternalProcessLaunchMode.ShellOpen));
    }

    [Fact]
    public async Task Missing_target_is_reported_without_launching_the_file_manager()
    {
        using var temp = new TemporaryDirectory();
        var launcher = new RecordingProcessLauncher();
        var service = new WindowsPathRevealService(launcher);

        var result = await service.RevealAsync(
            new PathRevealTarget(
                Path.Combine(temp.Path, "missing.flac"),
                PathRevealTargetKind.File),
            TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeFalse();
        result.FailureReason.Should().Be(PathRevealFailureReason.TargetMissing);
        result.Message.Should().Contain("no longer exists");
        launcher.Requests.Should().BeEmpty();
    }

    [Fact]
    public void Folder_tree_requires_exactly_one_eligible_row_and_does_not_probe_on_selection()
    {
        var reveal = new RecordingPathRevealService();
        var pane = CreatePane(reveal);
        var file = CreateFileRow(AudioLocationStatus.Unverified);
        var folder = CreateFolderRow(AudioLocationStatus.Stale);
        pane.SetRows([file, folder]);

        pane.SetSelectedRows([file]);
        reveal.Targets.Should().BeEmpty();
        pane.RevealInFileManagerCommand.CanExecute(null).Should().BeTrue();
        pane.RevealInFileManagerCommand.Execute(null);
        TestWait.Until(() => reveal.Targets.Count == 1, timeout: TimeSpan.FromSeconds(1));
        reveal.Targets.Single().Should().Be(new PathRevealTarget(
            Path.Combine(file.FolderPath, file.FilePath),
            PathRevealTargetKind.File));

        pane.SetSelectedRows([folder]);
        pane.RevealInFileManagerCommand.CanExecute(null).Should().BeTrue();
        pane.RevealInFileManagerCommand.Execute(null);
        TestWait.Until(() => reveal.Targets.Count == 2, timeout: TimeSpan.FromSeconds(1));
        reveal.Targets.Last().Should().Be(new PathRevealTarget(folder.FolderPath, PathRevealTargetKind.Folder));

        pane.SetSelectedRows([file, folder]);
        pane.RevealInFileManagerCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Editor_location_exposes_one_folder_command_per_retained_occurrence()
    {
        var reveal = new RecordingPathRevealService();
        PathRevealResult? reported = null;
        var location = new DiscFileLocationViewModel(
            new AudioDiscLocationDisplayItem(@"C:\Music\Björk & Friends", AudioLocationStatus.Known),
            reveal,
            result => reported = result);

        reveal.Targets.Should().BeEmpty();
        location.RevealInFileManagerCommand.CanExecute(null).Should().BeTrue();
        location.RevealInFileManagerCommand.Execute(null);
        TestWait.Until(() => reveal.Targets.Count == 1, timeout: TimeSpan.FromSeconds(1));

        reveal.Targets.Single().Should().Be(new PathRevealTarget(
            @"C:\Music\Björk & Friends",
            PathRevealTargetKind.Folder));
        reported.Should().NotBeNull();
        location.FileManagerAutomationName.Should().Contain(@"C:\Music\Björk & Friends");
    }

    private static FolderTreePaneViewModel CreatePane(IPathRevealService reveal) =>
        new(
            "test",
            "Test",
            "Test root",
            "test-root",
            (_, _) => Task.CompletedTask,
            _ => { },
            _ => { },
            (_, _, _) => { },
            pathRevealService: reveal);

    private static FolderTreeRowViewModel CreateFileRow(AudioLocationStatus status)
    {
        var disc = new AudioDiscLocationObservation(
            "test-root", "Disc #0001", 1, null, AudioFolderNamingFormat.TrailingHash,
            status, 1, DateTime.UtcNow, DateTime.UtcNow);
        var location = new AudioFileLocationObservation(
            disc, "01 – test.flac", 1, status, DateTime.UtcNow, DateTime.UtcNow);
        return new FolderTreeRowViewModel(
            1, 1, 1, "Disc", "", "MUSIC", @"C:\Music\Disc #0001", location.RelativeFilePath,
            status.ToString().ToLowerInvariant(), location, "1: Disc", "Disc #0001",
            AudioFolderNamingFormat.TrailingHash, status);
    }

    private static FolderTreeRowViewModel CreateFolderRow(AudioLocationStatus status) =>
        new(
            2, 2, null, "Empty disc", "", "MUSIC", @"C:\Music\Empty disc #0002", "(no FLAC files)",
            status.ToString().ToLowerInvariant(), null, "2: Empty disc", "Empty disc #0002",
            AudioFolderNamingFormat.TrailingHash, status);

    // Captures shell launch targets so tests can verify reveal requests independently of Windows Explorer.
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

    // Records which retained occurrence the view asks the platform adapter to reveal.
    private sealed class RecordingPathRevealService : IPathRevealService
    {
        public List<PathRevealTarget> Targets { get; } = [];

        public Task<PathRevealResult> RevealAsync(
            PathRevealTarget target,
            CancellationToken cancellationToken = default)
        {
            Targets.Add(target);
            return Task.FromResult(PathRevealResult.Success("revealed"));
        }
    }

    // Owns the test paths used to validate actual folder and file existence.
    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "CadenzaPathRevealTests",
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
