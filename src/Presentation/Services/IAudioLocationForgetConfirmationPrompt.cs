using Cadenza.Application.Filesystem;

namespace Cadenza.Presentation.Services;

// Carries the display path and retained status the user reviews before forgetting an observation.
public sealed record AudioLocationForgetConfirmationItem(
    string Root,
    string FolderPath,
    string? FilePath,
    AudioLocationStatus Status);

// Binds the displayed reset list to the exact observations and counts that a confirmation approves.
public sealed record AudioLocationForgetConfirmationPlan(
    IReadOnlyCollection<AudioLocationForgetTarget> Targets,
    IReadOnlyCollection<AudioLocationForgetConfirmationItem> Items,
    int FolderObservationCount,
    int FileObservationCount);

// Lets Folder Tree require explicit approval of the observation reset without owning a dialog.
public interface IAudioLocationForgetConfirmationPrompt
{
    // Returns whether the user approved clearing the listed retained observations.
    Task<bool> ConfirmAsync(AudioLocationForgetConfirmationPlan plan);
}

// Declines a filepath history reset when an interactive prompt is unavailable.
public sealed class DefaultAudioLocationForgetConfirmationPrompt : IAudioLocationForgetConfirmationPrompt
{
    public Task<bool> ConfirmAsync(AudioLocationForgetConfirmationPlan plan) =>
        Task.FromResult(false);
}
