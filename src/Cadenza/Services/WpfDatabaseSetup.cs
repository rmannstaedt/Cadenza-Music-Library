using Cadenza.Infrastructure.Configuration;
using Microsoft.Data.SqlClient;
using System.Data.Common;
using System.Windows;

namespace Cadenza;

internal sealed class WpfDatabaseSetup(SqlConnectionSettings settings)
{
    public bool TryConfigure(string? initialMessage = null)
    {
        var (connection, settingsMessage) = settings.ReadForSetup();
        var dialog = new DatabaseSetupWindow(connection, settingsMessage ?? initialMessage);
        if (dialog.ShowDialog() != true || dialog.ConnectionString is not { } connectionString)
        {
            return false;
        }

        try
        {
            settings.Save(connectionString);
            return true;
        }
        catch (SqlConnectionSettingsException exception)
        {
            MessageBox.Show(exception.Message, "Database Setup", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    public static bool IsConnectionFailure(Exception exception) =>
        exception is SqlConnectionSettingsException or DbException or TimeoutException
        || (exception is InvalidOperationException
            && exception.Message.Contains("connection string", StringComparison.OrdinalIgnoreCase))
        || (exception.InnerException is not null && IsConnectionFailure(exception.InnerException));

    public static string DescribeFailure(Exception exception)
    {
        if (exception is SqlConnectionSettingsException settingsFailure)
        {
            return settingsFailure.Message;
        }

        if (exception is SqlException sql)
        {
            return $"The SQL connection failed (error {sql.Number}). Check the server, sign-in, and certificate settings.";
        }

        if (exception is TimeoutException)
        {
            return "The SQL connection timed out. Check the server name and whether it is reachable.";
        }

        return exception.InnerException is { } cause
            ? DescribeFailure(cause)
            : "Cadenza could not connect to the database. Check the server, sign-in, and certificate settings.";
    }
}
