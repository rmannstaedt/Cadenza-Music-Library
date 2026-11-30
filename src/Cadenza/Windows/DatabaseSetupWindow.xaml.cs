using Cadenza.Infrastructure.Configuration;
using Microsoft.Data.SqlClient;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Cadenza;

// Collects a database endpoint and credentials and shows probe results before accepting setup changes.
public partial class DatabaseSetupWindow : Window
{
    private static readonly DependencyPropertyDescriptor ServerText =
        DependencyPropertyDescriptor.FromProperty(ComboBox.TextProperty, typeof(ComboBox));

    private static readonly string[] DefaultServerSuggestions =
    [
        @"(localdb)\MSSQLLocalDB",
        @".\SQLEXPRESS",
        "localhost",
        Environment.MachineName
    ];

    private readonly SqlConnectionStringBuilder savedOptions;
    private readonly Func<string, CancellationToken, Task> testConnection;
    private readonly Func<string, CancellationToken, Task<IReadOnlyList<string>>> readDatabaseNames;
    private readonly Action acceptDialog;
    private string displayedServer;
    private CancellationTokenSource? activeProbe;
    private bool closing;

    // Uses the real SQL server probes when the host opens Database Setup.
    public DatabaseSetupWindow(SqlConnectionStringBuilder connection, string? initialErrorMessage)
        : this(connection, initialErrorMessage, SqlServerSetupProbe.TestAsync, SqlServerSetupProbe.ReadDatabaseNamesAsync)
    {
    }

    internal DatabaseSetupWindow(
        SqlConnectionStringBuilder connection, string? initialErrorMessage,
        Func<string, CancellationToken, Task> testConnection,
        Func<string, CancellationToken, Task<IReadOnlyList<string>>> readDatabaseNames,
        Action? acceptDialog = null)
    {
        this.testConnection = testConnection;
        this.readDatabaseNames = readDatabaseNames;
        this.acceptDialog = acceptDialog ?? (() => DialogResult = true);
        WindowResizeHitTarget.Attach(this);
        InitializeComponent();
        foreach (var suggestion in DefaultServerSuggestions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ServerComboBox.Items.Add(suggestion);
        }

        ServerComboBox.Text = string.IsNullOrWhiteSpace(connection.DataSource)
            ? DefaultServerSuggestions[0]
            : connection.DataSource;
        DatabaseComboBox.Text = string.IsNullOrWhiteSpace(connection.InitialCatalog) ? "Cadenza" : connection.InitialCatalog;
        AuthenticationComboBox.SelectedIndex = connection.IntegratedSecurity ? 0 : 1;
        UserNameTextBox.Text = connection.UserID;
        PasswordBox.Password = connection.IntegratedSecurity ? string.Empty : connection.Password;

        savedOptions = new SqlConnectionStringBuilder(connection.ConnectionString);
        savedOptions.Remove("Password");
        displayedServer = ServerComboBox.Text.Trim();
        ApplyEndpointOptions(displayedServer);
        ServerText.AddValueChanged(ServerComboBox, OnServerChanged);
        UserNameTextBox.TextChanged += (_, _) => PasswordBox.Clear();
        Closed += (_, _) => ServerText.RemoveValueChanged(ServerComboBox, OnServerChanged);
        UpdateAuthenticationFields();

        if (string.IsNullOrWhiteSpace(initialErrorMessage))
        {
            SetStatus("Enter the SQL Server connection details, then test and save.", "Cadenza.InkBrush");
        }
        else
        {
            SetStatus(initialErrorMessage, "Cadenza.DangerTextBrush");
        }
    }

    public string? ConnectionString { get; private set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel)
        {
            closing = true;
            activeProbe?.Cancel();
        }
    }

    private void OnServerChanged(object? sender, EventArgs e)
    {
        var server = ServerComboBox.Text.Trim();
        if (server.Equals(displayedServer, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        displayedServer = server;
        PasswordBox.Clear();
        ApplyEndpointOptions(server);
    }

    private void ApplyEndpointOptions(string server)
    {
        var savedEndpoint = IsSavedEndpoint(server);
        var options = savedEndpoint ? savedOptions : DatabaseConnectionDefaults.ForServer(server);
        EncryptCheckBox.IsChecked = options.Encrypt != SqlConnectionEncryptOption.Optional;
        EncryptCheckBox.IsEnabled = savedEndpoint || DatabaseConnectionDefaults.IsLocalDb(server);
        TrustServerCertificateCheckBox.IsChecked = options.TrustServerCertificate;
        TrustServerCertificateCheckBox.IsEnabled = options.Encrypt != SqlConnectionEncryptOption.Strict;
    }

    private bool IsSavedEndpoint(string server) =>
        server.Equals(savedOptions.DataSource.Trim(), StringComparison.OrdinalIgnoreCase);

    private void AuthenticationComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateAuthenticationFields();
    }

    private async void TestConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        await TestConnectionAsync(saving: false);
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        await TestConnectionAsync(saving: true);
    }

    private async void LoadDatabasesButton_Click(object sender, RoutedEventArgs e)
    {
        await LoadDatabasesAsync();
    }

    internal Task LoadDatabasesAsync() => RunProbeAsync(
        "Loading databases...",
        token => readDatabaseNames(BuildConnectionString(requireDatabase: false), token),
        names =>
        {
            var currentText = DatabaseComboBox.Text;
            DatabaseComboBox.Items.Clear();
            foreach (var name in names)
            {
                DatabaseComboBox.Items.Add(name);
            }

            DatabaseComboBox.Text = string.IsNullOrWhiteSpace(currentText) ? "Cadenza" : currentText;
            DatabaseComboBox.IsDropDownOpen = names.Count > 0;
            SetStatus("Database list loaded.", "Cadenza.AccentTextBrush");
        });

    private void UpdateAuthenticationFields()
    {
        if (UserNameTextBox is null || PasswordBox is null)
        {
            return;
        }

        var usesSqlAuthentication = AuthenticationComboBox.SelectedIndex == 1;
        UserNameTextBox.IsEnabled = usesSqlAuthentication;
        PasswordBox.IsEnabled = usesSqlAuthentication;
    }

    internal Task TestConnectionAsync(bool saving) => RunProbeAsync(
        "Testing connection...",
        async token =>
        {
            var connectionString = BuildConnectionString(requireDatabase: saving);
            await testConnection(connectionString, token);
            return connectionString;
        },
        verified =>
        {
            if (saving)
            {
                ConnectionString = verified;
                acceptDialog();
            }
            else
            {
                SetStatus("Connection succeeded. Cadenza will create or migrate the selected database at startup if the login has permission.", "Cadenza.AccentTextBrush");
            }
        });

    private async Task RunProbeAsync<T>(
        string pendingStatus, Func<CancellationToken, Task<T>> probe, Action<T> onSuccess)
    {
        if (closing || activeProbe is not null)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        activeProbe = cancellation;
        try
        {
            SetBusy(true);
            SetStatus(pendingStatus, "Cadenza.InkBrush");
            var result = await probe(cancellation.Token);
            if (!closing && !cancellation.IsCancellationRequested)
            {
                onSuccess(result);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (closing || IsExpectedSetupException(exception))
        {
            if (!closing)
            {
                SetStatus(WpfDatabaseSetup.DescribeFailure(exception), "Cadenza.DangerTextBrush");
            }
        }
        finally
        {
            activeProbe = null;
            if (!closing)
            {
                SetBusy(false);
            }
        }
    }

    private string BuildConnectionString(bool requireDatabase)
    {
        var server = ServerComboBox.Text.Trim();
        var database = DatabaseComboBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(server))
        {
            throw new SqlConnectionSettingsException("SQL Server is required.");
        }

        if (requireDatabase && string.IsNullOrWhiteSpace(database))
        {
            throw new SqlConnectionSettingsException("Database is required.");
        }

        var savedEndpoint = IsSavedEndpoint(server);
        var builder = savedEndpoint
            ? new SqlConnectionStringBuilder(savedOptions.ConnectionString)
            : DatabaseConnectionDefaults.ForServer(server);
        var requireEncryption = !savedEndpoint && !DatabaseConnectionDefaults.IsLocalDb(server);
        if (builder.Encrypt != SqlConnectionEncryptOption.Strict || EncryptCheckBox.IsChecked != true)
        {
            builder.Encrypt = requireEncryption || EncryptCheckBox.IsChecked == true
                ? SqlConnectionEncryptOption.Mandatory
                : SqlConnectionEncryptOption.Optional;
        }

        builder.InitialCatalog = database;
        builder.TrustServerCertificate = TrustServerCertificateCheckBox.IsChecked == true;
        builder.PersistSecurityInfo = false;
        builder.IntegratedSecurity = AuthenticationComboBox.SelectedIndex == 0;
        if (builder.IntegratedSecurity)
        {
            builder.Remove("User ID");
            builder.Remove("Authentication");
        }
        else
        {
            var userName = UserNameTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(userName))
            {
                throw new SqlConnectionSettingsException("User name is required for SQL Server Authentication.");
            }

            builder.UserID = userName;
            builder.Password = PasswordBox.Password;
        }

        return builder.ConnectionString;
    }

    private void SetBusy(bool value)
    {
        ConnectionFields.IsEnabled = !value;
        TestConnectionButton.IsEnabled = !value;
        SaveButton.IsEnabled = !value;
    }

    private void SetStatus(string message, string brushKey)
    {
        StatusTextBlock.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        StatusTextBlock.Text = message;
    }

    private static bool IsExpectedSetupException(Exception exception) =>
        exception is ArgumentException or InvalidOperationException or OperationCanceledException
        || WpfDatabaseSetup.IsConnectionFailure(exception);
}
