using Cadenza.Application.Models;

namespace Cadenza.Presentation.Services;

// Lets the editor request confirmation of the calculated track and disc removals.
public interface IDeleteConfirmationPrompt
{
    // Returns the decision for the exact delete plan shown to the user.
    Task<bool> ConfirmDeleteAsync(DeletePlanModel plan);
}
