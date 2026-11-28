using Cadenza.Application.Models;

namespace Cadenza.Presentation.Services;

// Provides a conservative default when the editor has no interactive delete confirmation.
public sealed class DefaultDeleteConfirmationPrompt : IDeleteConfirmationPrompt
{
    // Returns a declined decision when no confirmation surface is available.
    public Task<bool> ConfirmDeleteAsync(DeletePlanModel plan)
    {
        return Task.FromResult(false);
    }
}
