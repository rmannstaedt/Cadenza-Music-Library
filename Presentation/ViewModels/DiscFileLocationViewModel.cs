using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.Commands;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class DiscFileLocationViewModel
{
    private readonly IPathRevealService? pathRevealService;
    private readonly Action<PathRevealResult> reportResult;
    private readonly PathRevealTarget? target;

    public DiscFileLocationViewModel(
        AudioDiscLocationDisplayItem location,
        IPathRevealService? pathRevealService,
        Action<PathRevealResult> reportResult)
    {
        Path = location.Path;
        Status = location.Status.ToString().ToLowerInvariant();
        this.pathRevealService = pathRevealService;
        this.reportResult = reportResult;
        target = PathRevealEligibility.Create(
            location.Path,
            relativeFilePath: null,
            isPhysicalFile: false,
            location.Status);
        RevealInExplorerCommand = new AsyncRelayCommand(
            RevealInExplorerAsync,
            () => this.pathRevealService is not null && target is not null);
    }

    public string Path { get; }

    public string Status { get; }

    public string ExplorerAutomationName => $"Show disc folder in Explorer: {Path}";

    public AsyncRelayCommand RevealInExplorerCommand { get; }

    private async Task RevealInExplorerAsync()
    {
        if (pathRevealService is null || target is null)
        {
            return;
        }

        try
        {
            reportResult(await pathRevealService.RevealAsync(target));
        }
        catch (Exception exception)
        {
            reportResult(PathRevealResult.Failure(
                PathRevealFailureReason.LaunchFailed,
                $"Explorer could not be opened: {exception.Message}"));
        }
    }
}
