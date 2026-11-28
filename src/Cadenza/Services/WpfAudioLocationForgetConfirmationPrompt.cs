using System.IO;
using System.Text;
using System.Windows;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Uses WPF to present the exact retained observations selected for a reset.
public sealed class WpfAudioLocationForgetConfirmationPrompt : IAudioLocationForgetConfirmationPrompt
{
    // Returns approval only after the user confirms the displayed folder and file evidence.
    public Task<bool> ConfirmAsync(AudioLocationForgetConfirmationPlan plan)
    {
        var result = MessageBox.Show(
            CreateMessage(plan),
            "Forget database observations",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        return Task.FromResult(result == MessageBoxResult.OK);
    }

    private static string CreateMessage(AudioLocationForgetConfirmationPlan plan)
    {
        var message = new StringBuilder();
        message.AppendLine(
            $"Forget {plan.FolderObservationCount} folder observation(s) and {plan.FileObservationCount} file observation(s) from the Cadenza database?");
        message.AppendLine();

        foreach (var item in plan.Items.Take(8))
        {
            var path = item.FilePath is null
                ? item.FolderPath
                : Path.Combine(item.FolderPath, item.FilePath);
            message.AppendLine($"- {item.Root}: {path} [{item.Status.ToString().ToLowerInvariant()}]");
        }

        if (plan.Items.Count > 8)
        {
            message.AppendLine($"- and {plan.Items.Count - 8} more...");
        }

        message.AppendLine();
        message.AppendLine("This removes only Cadenza's last-known database observations.");
        message.AppendLine("It does not delete or change folders, files, catalog discs, or catalog tracks.");
        message.AppendLine("A later explicit filesystem refresh will rediscover any location that still exists.");
        message.AppendLine();
        message.Append("This cannot be undone inside Cadenza.");
        return message.ToString();
    }
}
