using System.Windows;
using Cadenza.Infrastructure.Configuration;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Opens Database Setup and explains when the newly saved connection takes effect.
public sealed class WpfWorkstationSettingsActions(SqlConnectionSettings databaseSettings) : IWorkstationSettingsActions
{
    public Task SelectSqlServerAsync()
    {
        if (new WpfDatabaseSetup(databaseSettings).TryConfigure())
        {
            MessageBox.Show(
                "Database settings were saved. Restart Cadenza to use the new database connection.",
                "Database Setup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        return Task.CompletedTask;
    }
}
