using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Presentation.Services;

public interface IFolderTransformationConfirmationPrompt
{
    Task<bool> ConfirmAsync(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds);
}
