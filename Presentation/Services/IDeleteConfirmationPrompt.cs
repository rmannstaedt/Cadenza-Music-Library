using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.Services;

public interface IDeleteConfirmationPrompt
{
    Task<bool> ConfirmDeleteAsync(DeletePlanModel plan);
}
