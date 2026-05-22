using System.Text;
using System.Windows;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfDeleteConfirmationPrompt : IDeleteConfirmationPrompt
{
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
            message.AppendLine(
                $"Delete all {disc.TrackCount} track(s) from CD {disc.DiscIndex} \"{disc.DiscTitle}\"?");
            message.AppendLine("This will also delete the disc.");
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
            message.AppendLine("This will also delete the following disc(s), because all tracks on them are being deleted:");

            foreach (var disc in plan.Discs)
            {
                message.AppendLine($"- CD {disc.DiscIndex}: {disc.DiscTitle}");
            }
        }

        message.AppendLine();
        message.Append("This cannot be undone.");
        return message.ToString();
    }
}
