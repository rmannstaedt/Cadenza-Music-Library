using Cadenza.Application.Models;

namespace Cadenza.Presentation.Services;

public interface IDeleteConfirmationPrompt
{
    Task<bool> ConfirmDeleteAsync(DeletePlanModel plan);
}
