using System.Text;
using System.Windows;
using Cadenza.Application.Models;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Presents the editor's catalog deletion plan using the host's WPF confirmation dialog.
public sealed class WpfDeleteConfirmationPrompt : IDeleteConfirmationPrompt
{
    // Shows the affected rows and confirms explicit approval before the delete workflow continues.
    public Task<bool> ConfirmDeleteAsync(DeletePlanModel plan)
    {
        var result = MessageBox.Show(
            CreateMessage(plan),
            "Confirm delete",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);

        return Task.FromResult(result == MessageBoxResult.OK);
    }

    private static string CreateMessage(DeletePlanModel plan)
    {
        var message = new StringBuilder();

        if (plan.DiscCount == 1 && plan.TrackCount == plan.Discs.Single().TrackCount)
        {
            var disc = plan.Discs.Single();
            AppendDiscDeletionWarningHeader(message);
            message.AppendLine(
                $"This operation will DELETE all {disc.TrackCount} tracks from disc {disc.DiscIndex} {disc.DiscTitle}.");
            message.AppendLine();
            message.AppendLine("THE ENTIRE DISC WILL BE DELETED.");
            message.AppendLine("The disc can not be restored from inside Cadenza.");
            message.AppendLine("This cannot be undone.");
            message.AppendLine();
            AppendDiscDeletionFooter(message);
        }
        else
        {
            message.AppendLine($"Delete {plan.TrackCount} selected track(s)?");

            foreach (var track in plan.Tracks.Take(5))
            {
                message.AppendLine($"- CD {track.DiscIndex}: {track.TrackTitle}");
            }

            if (plan.Tracks.Count > 5)
            {
                message.AppendLine($"- and {plan.Tracks.Count - 5} more...");
            }
        }

        if (plan.DiscCount > 0 && plan.TrackCount != plan.Discs.Sum(disc => disc.TrackCount))
        {
            message.AppendLine();
            AppendDiscDeletionWarningHeader(message);
            message.AppendLine("The following disc(s) will also be deleted because all tracks on them are being deleted:");

            foreach (var disc in plan.Discs)
            {
                message.AppendLine($"- CD {disc.DiscIndex}: {disc.DiscTitle}");
            }

            message.AppendLine();
            message.AppendLine("Those discs can not be restored from inside Cadenza.");
            message.AppendLine("This cannot be undone.");
            message.AppendLine();
            AppendDiscDeletionFooter(message);
        }

        if (plan.DiscCount == 0)
        {
            message.AppendLine();
            message.Append("This cannot be undone.");
        }

        return message.ToString();
    }

    private static void AppendDiscDeletionWarningHeader(StringBuilder message)
    {
        message.AppendLine("PLEASE READ CAREFULLY!");
        message.AppendLine("- Ignoring this warning may have unintended and drastic consequences...");
        message.AppendLine();
    }

    private static void AppendDiscDeletionFooter(StringBuilder message)
    {
        message.Append("(hot tip! press CANCEL to abort this operation!)");
    }
}
