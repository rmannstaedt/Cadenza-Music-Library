using Microsoft.Data.SqlClient;
using System.Windows;
using System.Windows.Media;

namespace MusicLibrary;

public partial class DatabaseSetupWindow : Window
{
    private const int SqlConnectionTimeoutSeconds = 15;

    private static readonly string[] DefaultServerSuggestions =
    [
        "(localdb)\\MSSQLLocalDB",
        ".\\SQLEXPRESS",
        "localhost",
        Environment.MachineName
    ];

    private bool isBusy;

    public DatabaseSetupWindow(string? currentConnectionString, string? initialErrorMessage)
    {
        WindowResizeHitTarget.Attach(this);
        InitializeComponent();
        LoadServerSuggestions();
        LoadCurrentConnectionString(currentConnectionString);
        UpdateAuthenticationFields();

        if (string.IsNullOrWhiteSpace(initialErrorMessage))
        {
            SetNeutralStatus("Enter the SQL Server connection details, then test and save.");
        }
        else
        {
            SetFailureStatus(initialErrorMessage);
        }
    }

    public string? ConnectionString { get; private set; }

    private void LoadServerSuggestions()
    {
        foreach (var suggestion in DefaultServerSuggestions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ServerComboBox.Items.Add(suggestion);
        }
    }

    private void LoadCurrentConnectionString(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            ServerComboBox.Text = "(localdb)\\MSSQLLocalDB";
            DatabaseComboBox.Text = "MusicLibrary";
            return;
        }

        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString);

            ServerComboBox.Text = string.IsNullOrWhiteSpace(builder.DataSource)
                ? "(localdb)\\MSSQLLocalDB"
                : builder.DataSource;

            DatabaseComboBox.Text = string.IsNullOrWhiteSpace(builder.InitialCatalog)
                ? "MusicLibrary"
                : builder.InitialCatalog;

            AuthenticationComboBox.SelectedIndex = builder.IntegratedSecurity ? 0 : 1;
            UserNameTextBox.Text = builder.UserID;
            PasswordBox.Password = builder.Password;
            EncryptCheckBox.IsChecked = ReadBoolean(builder, "Encrypt", true);
            TrustServerCertificateCheckBox.IsChecked = ReadBoolean(builder, "TrustServerCertificate", true);
        }
        catch (ArgumentException)
        {
            ServerComboBox.Text = "(localdb)\\MSSQLLocalDB";
            DatabaseComboBox.Text = "MusicLibrary";
        }
    }

    private void AuthenticationComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateAuthenticationFields();
    }

    private async void TestConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        await TestConnectionAsync(showSuccess: true);
    }

    private async void LoadDatabasesButton_Click(object sender, RoutedEventArgs e)
    {
        await LoadDatabasesAsync();
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!await TestConnectionAsync(showSuccess: false))
        {
            return;
        }

        ConnectionString = BuildConnectionString();
        DialogResult = true;
        Close();
    }

    private void UpdateAuthenticationFields()
    {
        if (UserNameTextBox is null || PasswordBox is null)
        {
            return;
        }

        var usesSqlAuthentication = UsesSqlAuthentication();
        UserNameTextBox.IsEnabled = usesSqlAuthentication;
        PasswordBox.IsEnabled = usesSqlAuthentication;
    }

    private async Task<bool> TestConnectionAsync(bool showSuccess)
    {
        if (isBusy)
        {
            return false;
        }

        try
        {
            SetBusy(true);
            SetNeutralStatus("Testing connection...");

            var connectionString = BuildConnectionString(initialCatalog: "master", requireDatabase: false);
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();

            if (showSuccess)
            {
                SetSuccessStatus("Connection succeeded. Music Library will create or migrate the selected database at startup if the login has permission.");
            }

            return true;
        }
        catch (Exception exception) when (IsExpectedSetupException(exception))
        {
            SetFailureStatus(exception.Message);
            return false;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task LoadDatabasesAsync()
    {
        if (isBusy)
        {
            return;
        }

        try
        {
            SetBusy(true);
            SetNeutralStatus("Loading databases...");

            var currentText = DatabaseComboBox.Text;
            var connectionString = BuildConnectionString(initialCatalog: "master", requireDatabase: false);
            var databaseNames = new List<string>();

            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT [name] FROM sys.databases WHERE [state] = 0 ORDER BY [name]";

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                databaseNames.Add(reader.GetString(0));
            }

            DatabaseComboBox.Items.Clear();
            foreach (var databaseName in databaseNames)
            {
                DatabaseComboBox.Items.Add(databaseName);
            }

            DatabaseComboBox.Text = string.IsNullOrWhiteSpace(currentText) ? "MusicLibrary" : currentText;
            DatabaseComboBox.IsDropDownOpen = databaseNames.Count > 0;
            SetSuccessStatus("Database list loaded.");
        }
        catch (Exception exception) when (IsExpectedSetupException(exception))
        {
            SetFailureStatus(exception.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private string BuildConnectionString(string? initialCatalog = null, bool requireDatabase = true)
    {
        var server = ServerComboBox.Text.Trim();
        var database = DatabaseComboBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(server))
        {
            throw new InvalidOperationException("SQL Server is required.");
        }

        if (requireDatabase && string.IsNullOrWhiteSpace(database))
        {
            throw new InvalidOperationException("Database is required.");
        }

        var builder = new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = initialCatalog ?? database,
            TrustServerCertificate = TrustServerCertificateCheckBox.IsChecked == true,
            ConnectTimeout = SqlConnectionTimeoutSeconds
        };

        builder["Encrypt"] = EncryptCheckBox.IsChecked == true;

        if (UsesSqlAuthentication())
        {
            var userName = UserNameTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(userName))
            {
                throw new InvalidOperationException("User name is required for SQL Server Authentication.");
            }

            builder.UserID = userName;
            builder.Password = PasswordBox.Password;
        }
        else
        {
            builder.IntegratedSecurity = true;
        }

        return builder.ConnectionString;
    }

    private bool UsesSqlAuthentication()
    {
        return AuthenticationComboBox.SelectedIndex == 1;
    }

    private static bool ReadBoolean(
        SqlConnectionStringBuilder builder,
        string key,
        bool defaultValue)
    {
        return builder.ContainsKey(key)
            && bool.TryParse(builder[key]?.ToString(), out var value)
            ? value
            : defaultValue;
    }

    private void SetBusy(bool value)
    {
        isBusy = value;
        TestConnectionButton.IsEnabled = !value;
        LoadDatabasesButton.IsEnabled = !value;
        SaveButton.IsEnabled = !value;
    }

    private void SetNeutralStatus(string message)
    {
        StatusTextBlock.Foreground = Brushes.Black;
        StatusTextBlock.Text = message;
    }

    private void SetSuccessStatus(string message)
    {
        StatusTextBlock.Foreground = Brushes.DarkGreen;
        StatusTextBlock.Text = message;
    }

    private void SetFailureStatus(string message)
    {
        StatusTextBlock.Foreground = Brushes.DarkRed;
        StatusTextBlock.Text = message;
    }

    private static bool IsExpectedSetupException(Exception exception)
    {
        return exception is InvalidOperationException
            or SqlException
            or TimeoutException;
    }
}
