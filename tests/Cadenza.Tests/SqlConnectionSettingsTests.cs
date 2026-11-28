using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using Cadenza.Infrastructure.Configuration;
using Cadenza.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cadenza.Tests;

// Verifies protected SQL settings migration, setup defaults, and cancellation of connection probes.
public sealed class SqlConnectionSettingsTests
{
    private const string FixturePassword = "Synthetic; SQL=ß secret!";

    [Fact]
    public void Migration_protects_both_connection_aliases_and_preserves_explicit_settings()
    {
        using var profile = new TestProfile();
        profile.Write(
            CreateSqlConnection("current.internal", SqlConnectionEncryptOption.Strict),
            CreateSqlConnection("legacy.internal", SqlConnectionEncryptOption.Mandatory, trust: true));

        var first = new SqlConnectionStringBuilder(profile.Settings.Resolve());

        first.Password.Should().Be(FixturePassword);
        first.Encrypt.Should().Be(SqlConnectionEncryptOption.Strict);
        first.TrustServerCertificate.Should().BeFalse();
        first.PersistSecurityInfo.Should().BeFalse();
        var saved = File.ReadAllText(profile.Path);
        saved.Should().NotContain(FixturePassword);
        var root = JsonNode.Parse(saved)!;
        var connections = root["ConnectionStrings"]!;
        var protectedPasswords = root["ProtectedSqlPasswords"]!;
        new SqlConnectionStringBuilder(connections["Cadenza"]!.GetValue<string>())
            .ShouldSerialize("Password").Should().BeFalse();
        var legacy = new SqlConnectionStringBuilder(connections["MusicLibrary"]!.GetValue<string>());
        legacy.ShouldSerialize("Password").Should().BeFalse();
        legacy.TrustServerCertificate.Should().BeTrue();
        protectedPasswords["Cadenza"]!.GetValue<string>().Should().NotBeNullOrEmpty();
        protectedPasswords["MusicLibrary"]!.GetValue<string>().Should().NotBeNullOrEmpty();
        root["Unrelated"]!["Setting"]!.GetValue<string>().Should().Be("retained");

        var restarted = new SqlConnectionSettings(new UserConfigurationFile(profile.Path));
        new SqlConnectionStringBuilder(restarted.Resolve()).Password.Should().Be(FixturePassword);
        File.ReadAllText(profile.Path).Should().Be(saved);
        Directory.GetFiles(profile.Directory, "*.tmp").Should().BeEmpty();
    }

    [Fact]
    public void A_legacy_only_sql_login_can_be_resolved_after_upgrade_and_earlier_readers_see_only_connection_options()
    {
        using var profile = new TestProfile();
        profile.Write(null, CreateSqlConnection("legacy.internal", SqlConnectionEncryptOption.Optional));

        var effective = new SqlConnectionStringBuilder(profile.Settings.Resolve());

        effective.Password.Should().Be(FixturePassword);
        effective.Encrypt.Should().Be(SqlConnectionEncryptOption.Optional);
        var previousReaderValue = JsonNode.Parse(File.ReadAllText(profile.Path))!
            ["ConnectionStrings"]!["MusicLibrary"]!.GetValue<string>();
        var previousReaderBuilder = new SqlConnectionStringBuilder(previousReaderValue);
        previousReaderBuilder.ShouldSerialize("Password").Should().BeFalse();
        previousReaderBuilder.DataSource.Should().Be(effective.DataSource);
        previousReaderBuilder.InitialCatalog.Should().Be(effective.InitialCatalog);
    }

    [Fact]
    public void Windows_authentication_keeps_its_settings_and_drops_an_unused_password()
    {
        using var profile = new TestProfile();
        const string integrated = "Server=old.internal;Database=Cadenza;Trusted_Connection=True;Encrypt=False;TrustServerCertificate=True";
        profile.Write(integrated, null);
        var original = File.ReadAllBytes(profile.Path);

        var connection = new SqlConnectionStringBuilder(profile.Settings.Resolve());

        connection.IntegratedSecurity.Should().BeTrue();
        connection.Encrypt.Should().Be(SqlConnectionEncryptOption.Optional);
        connection.TrustServerCertificate.Should().BeTrue();
        File.ReadAllBytes(profile.Path).Should().Equal(original);

        profile.Write(integrated + ";Pwd=unused-fixture-password", null);
        profile.Settings.Resolve().Should().NotContain("unused-fixture-password");
        File.ReadAllText(profile.Path).Should().NotContain("unused-fixture-password").And.NotContain("ProtectedSqlPasswords");
    }

    [Fact]
    public void Saving_an_explicitly_empty_password_round_trips_and_switching_to_integrated_removes_it()
    {
        using var profile = new TestProfile();
        var connection = new SqlConnectionStringBuilder(CreateSqlConnection("host.internal", SqlConnectionEncryptOption.Mandatory))
        {
            Password = string.Empty
        };
        profile.Settings.Save(connection.ConnectionString);

        var restored = new SqlConnectionStringBuilder(profile.Settings.Resolve());
        JsonNode.Parse(File.ReadAllText(profile.Path))!["ProtectedSqlPasswords"]!["Cadenza"].Should().NotBeNull();
        restored.Password.Should().BeEmpty();

        profile.Settings.Save(SqlConnectionSettings.LocalDefault);
        JsonNode.Parse(File.ReadAllText(profile.Path))!["ProtectedSqlPasswords"]!["Cadenza"].Should().BeNull();
        new SqlConnectionStringBuilder(profile.Settings.Resolve()).IntegratedSecurity.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_protection_or_readback_failure_keeps_the_original_file(bool rejectAtProtection)
    {
        using var profile = new TestProfile();
        profile.Write(CreateSqlConnection("host.internal", SqlConnectionEncryptOption.Mandatory), null);
        var before = File.ReadAllBytes(profile.Path);
        var settings = new SqlConnectionSettings(new UserConfigurationFile(profile.Path), new RejectingProtector(rejectAtProtection));

        var failure = FluentActions.Invoking(() => settings.Resolve()).Should().Throw<SqlConnectionSettingsException>().Which;

        failure.ToString().Should().NotContain(FixturePassword);
        File.ReadAllBytes(profile.Path).Should().Equal(before);
        Directory.GetFiles(profile.Directory, "*.tmp").Should().BeEmpty();
    }

    [Fact]
    public void An_unavailable_settings_file_restarts_migration_without_a_partial_overwrite()
    {
        using var profile = new TestProfile();
        profile.Write(CreateSqlConnection("host.internal", SqlConnectionEncryptOption.Mandatory), null);
        var original = File.ReadAllBytes(profile.Path);
        using (File.Open(profile.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            FluentActions.Invoking(() => profile.Settings.Resolve()).Should().Throw<SqlConnectionSettingsException>();
            File.ReadAllBytes(profile.Path).Should().Equal(original);
            Directory.GetFiles(profile.Directory, "*.tmp").Should().BeEmpty();
        }

        new SqlConnectionStringBuilder(profile.Settings.Resolve()).Password.Should().Be(FixturePassword);
        File.ReadAllText(profile.Path).Should().NotContain(FixturePassword);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_unavailable_windows_secret_requests_setup_and_prefills_only_non_secret_fields(bool removeProtectedValue)
    {
        using var profile = new TestProfile();
        profile.Settings.Save(CreateSqlConnection("host.internal", SqlConnectionEncryptOption.Mandatory));
        if (removeProtectedValue)
        {
            new UserConfigurationFile(profile.Path).Update(root => root.Remove("ProtectedSqlPasswords"));
        }

        var settings = new SqlConnectionSettings(new UserConfigurationFile(profile.Path), new RejectingProtector(rejectAtProtection: true));
        var before = File.ReadAllBytes(profile.Path);
        var exception = FluentActions.Invoking(() => settings.Resolve()).Should().Throw<SqlConnectionSettingsException>().Which;
        exception.Message.Should().Contain("Database Setup");
        exception.ToString().Should().NotContain(FixturePassword);
        var (connection, message) = settings.ReadForSetup();
        connection.DataSource.Should().Be("host.internal");
        connection.UserID.Should().Be("fixture-login");
        connection.ShouldSerialize("Password").Should().BeFalse();
        message.Should().Be(exception.Message);
        File.ReadAllBytes(profile.Path).Should().Equal(before);
    }

    [Fact]
    public void A_protected_password_does_not_follow_a_hand_edited_server_name()
    {
        using var profile = new TestProfile();
        profile.Settings.Save(CreateSqlConnection("old.internal", SqlConnectionEncryptOption.Mandatory));
        new UserConfigurationFile(profile.Path).Update(root =>
        {
            var saved = root["ConnectionStrings"]!.AsObject();
            var connection = new SqlConnectionStringBuilder(saved["Cadenza"]!.GetValue<string>())
            {
                DataSource = "new.internal"
            };
            saved["Cadenza"] = connection.ConnectionString;
        });

        FluentActions.Invoking(() => profile.Settings.Resolve())
            .Should().Throw<SqlConnectionSettingsException>().WithMessage("*Database Setup*");
        profile.Settings.ReadForSetup().Connection.Password.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Interactive")]
    [InlineData("ReplaceFromFile")]
    [InlineData("VerifyImportEncoding")]
    public void Every_production_host_uses_the_password_resolver_before_configuring_ef(string roleName)
    {
        using var profile = new TestProfile();
        profile.Write(CreateSqlConnection("host.internal", SqlConnectionEncryptOption.Mandatory), null);
        var role = Enum.Parse<CadenzaHostRole>(roleName);
        using var host = CadenzaHostFactory.Build(role, profile.Path, profile.Directory);
        using var database = host.Services.GetRequiredService<IDbContextFactory<CadenzaDbContext>>().CreateDbContext();

        new SqlConnectionStringBuilder(database.Database.GetConnectionString()).Password.Should().Be(FixturePassword);
        File.ReadAllText(profile.Path).Should().NotContain(FixturePassword);
    }

    [Fact]
    public void New_remote_connections_and_localdb_choose_the_expected_security_options()
    {
        var remote = DatabaseConnectionDefaults.ForServer("sql.example.test");
        remote.IntegratedSecurity.Should().BeTrue();
        remote.Encrypt.Should().Be(SqlConnectionEncryptOption.Mandatory);
        remote.TrustServerCertificate.Should().BeFalse();
        remote.ConnectTimeout.Should().Be(15);

        var local = DatabaseConnectionDefaults.ForServer(@"(localdb)\MSSQLLocalDB");
        local.IntegratedSecurity.Should().BeTrue();
        local.Encrypt.Should().Be(SqlConnectionEncryptOption.Optional);
        local.TrustServerCertificate.Should().BeTrue();
    }

    [Fact]
    public async Task Sql_setup_probes_honor_cancellation_before_connecting()
    {
        var connection = DatabaseConnectionDefaults.ForServer(@"(localdb)\MSSQLLocalDB").ConnectionString;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SqlServerSetupProbe.TestAsync(connection, cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => SqlServerSetupProbe.ReadDatabaseNamesAsync(connection, cancellation.Token));
    }

    [Theory]
    [InlineData("Save", "success")]
    [InlineData("Save", "failure")]
    [InlineData("Save", "cancellation")]
    [InlineData("Test", "success")]
    [InlineData("Test", "failure")]
    [InlineData("Test", "cancellation")]
    [InlineData("Load", "success")]
    [InlineData("Load", "failure")]
    [InlineData("Load", "cancellation")]
    public void Closing_setup_cancels_the_pending_probe_and_ignores_its_completion(string operation, string completion) =>
        WpfTestThread.RunWithDispatcher(async () =>
        {
            var options = DatabaseConnectionDefaults.ForServer(@"(localdb)\MSSQLLocalDB");
            options.InitialCatalog = "DisposableSetupFixture";
            var result = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationToken probedToken = default;
            var accepts = 0;
            Task<IReadOnlyList<string>> Probe(string _, CancellationToken token)
            {
                probedToken = token;
                return result.Task;
            }

            var dialog = new DatabaseSetupWindow(options, null, Probe, Probe, () => accepts++);
            var status = (TextBlock)dialog.FindName("StatusTextBlock");
            var databases = (ComboBox)dialog.FindName("DatabaseComboBox");
            var task = operation == "Load" ? dialog.LoadDatabasesAsync() : dialog.TestConnectionAsync(saving: operation == "Save");
            probedToken.CanBeCanceled.Should().BeTrue();
            var pendingStatus = status.Text;
            dialog.Close();
            probedToken.IsCancellationRequested.Should().BeTrue();

            switch (completion)
            {
                case "success":
                    result.SetResult(["Late result"]);
                    break;
                case "failure":
                    result.SetException(new TimeoutException("Late failure"));
                    break;
                default:
                    result.SetCanceled(probedToken);
                    break;
            }

            await task;
            dialog.ConnectionString.Should().BeNull();
            accepts.Should().Be(0);
            status.Text.Should().Be(pendingStatus);
            databases.Items.Count.Should().Be(0);

            var reopened = new DatabaseSetupWindow(options, null, (_, _) => Task.CompletedTask,
                (_, _) => Task.FromResult<IReadOnlyList<string>>([]), () => accepts++);
            try
            {
                await reopened.TestConnectionAsync(saving: true);
                accepts.Should().Be(1);
                new SqlConnectionStringBuilder(reopened.ConnectionString).InitialCatalog.Should().Be(options.InitialCatalog);
            }
            finally
            {
                reopened.Close();
            }
        });

    [Fact]
    public void Entering_a_new_server_in_setup_resets_inherited_trust_and_drops_the_prefilled_password()
    {
        WpfTestThread.Run(() =>
        {
            var existing = new SqlConnectionStringBuilder(
                CreateSqlConnection("saved.internal", SqlConnectionEncryptOption.Optional, trust: true));
            var dialog = new DatabaseSetupWindow(existing, initialErrorMessage: null);
            try
            {
                var server = (ComboBox)dialog.FindName("ServerComboBox");
                var encrypt = (CheckBox)dialog.FindName("EncryptCheckBox");
                var trust = (CheckBox)dialog.FindName("TrustServerCertificateCheckBox");
                var password = (PasswordBox)dialog.FindName("PasswordBox");
                encrypt.IsChecked.Should().BeFalse();
                trust.IsChecked.Should().BeTrue();
                password.Password.Should().Be(FixturePassword);

                server.Text = "new.internal";

                encrypt.IsChecked.Should().BeTrue();
                encrypt.IsEnabled.Should().BeFalse();
                trust.IsChecked.Should().BeFalse();
                trust.IsEnabled.Should().BeTrue();
                password.Password.Should().BeEmpty();
            }
            finally
            {
                dialog.Close();
            }
        });
    }

    private static string CreateSqlConnection(string server, SqlConnectionEncryptOption encryption, bool trust = false) =>
        new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = "Fixture",
            UserID = "fixture-login",
            Password = FixturePassword,
            Encrypt = encryption,
            TrustServerCertificate = trust
        }.ConnectionString;

    // Injects DPAPI boundary failures so tests can check that the existing settings survive.
    private sealed class RejectingProtector(bool rejectAtProtection) : ISqlPasswordProtector
    {
        public string Protect(SqlConnectionStringBuilder connection) =>
            rejectAtProtection ? throw new CryptographicException(FixturePassword) : "invalid-protected-value";

        public string Unprotect(SqlConnectionStringBuilder connection, string protectedPassword) =>
            throw new CryptographicException(FixturePassword);
    }

    // Owns an isolated profile file for protected credential and settings migration assertions.
    private sealed class TestProfile : IDisposable
    {
        private readonly DirectoryInfo directory = System.IO.Directory.CreateTempSubdirectory("CadenzaSqlSettings-");

        public TestProfile()
        {
            Settings = new SqlConnectionSettings(new UserConfigurationFile(Path));
        }

        public string Directory => directory.FullName;
        public string Path => System.IO.Path.Combine(Directory, "appsettings.json");
        public SqlConnectionSettings Settings { get; }

        public void Write(string? current, string? legacy)
        {
            File.WriteAllText(Path, JsonSerializer.Serialize(new
            {
                ConnectionStrings = new { Cadenza = current, MusicLibrary = legacy },
                Unrelated = new { Setting = "retained" }
            }));
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
