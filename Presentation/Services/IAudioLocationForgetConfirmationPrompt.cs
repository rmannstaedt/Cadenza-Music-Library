using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Presentation.Services;

public sealed record AudioLocationForgetConfirmationItem(
    string Root,
    string FolderPath,
    string? FilePath,
    AudioLocationStatus Status);

public sealed record AudioLocationForgetConfirmationPlan(
    IReadOnlyCollection<AudioLocationForgetTarget> Targets,
    IReadOnlyCollection<AudioLocationForgetConfirmationItem> Items,
    int FolderObservationCount,
    int FileObservationCount);

public interface IAudioLocationForgetConfirmationPrompt
{
    Task<bool> ConfirmAsync(AudioLocationForgetConfirmationPlan plan);
}

public sealed class DefaultAudioLocationForgetConfirmationPrompt : IAudioLocationForgetConfirmationPrompt
{
    public Task<bool> ConfirmAsync(AudioLocationForgetConfirmationPlan plan) =>
        Task.FromResult(false);
}
