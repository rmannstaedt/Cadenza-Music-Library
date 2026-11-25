using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Presentation.Commands;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Presents one retained disc location and exposes its explicit reveal action to the editor.
public sealed class DiscFileLocationViewModel
{
    private readonly IPathRevealService? pathRevealService;
    private readonly Action<PathRevealResult> reportResult;
    private readonly PathRevealTarget? target;

    // Builds the displayed path and status and wires the platform handoff through the supplied callback.
    public DiscFileLocationViewModel(
        AudioDiscLocationDisplayItem location,
        IPathRevealService? pathRevealService,
        Action<PathRevealResult> reportResult)
    {
        DisplayItem = location;
        Path = location.Path;
        Status = location.Status.ToString().ToLowerInvariant();
        this.pathRevealService = pathRevealService;
        this.reportResult = reportResult;
        target = PathRevealEligibility.Create(
            location.Path,
            relativeFilePath: null,
            isPhysicalFile: false,
            location.Status);
        RevealInFileManagerCommand = new AsyncRelayCommand(
            RevealInFileManagerAsync,
            () => this.pathRevealService is not null && target is not null);
    }

    public string Path { get; }
    internal AudioDiscLocationDisplayItem DisplayItem { get; }

    public string Status { get; }

    public string FileManagerAutomationName => $"Open disc folder in file manager: {Path}";

    public AsyncRelayCommand RevealInFileManagerCommand { get; }

    private async Task RevealInFileManagerAsync()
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
                $"The file manager could not be opened: {exception.Message}"));
        }
    }
}
