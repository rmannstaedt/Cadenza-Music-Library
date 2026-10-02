using Cadenza.Application.Models;

namespace Cadenza.Presentation.Services;

public sealed class DefaultDeleteConfirmationPrompt : IDeleteConfirmationPrompt
{
    public Task<bool> ConfirmDeleteAsync(DeletePlanModel plan)
    {
        return Task.FromResult(false);
    }
}
