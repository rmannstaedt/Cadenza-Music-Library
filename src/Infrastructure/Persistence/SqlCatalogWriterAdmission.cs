using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Cadenza.Application.Abstractions;

namespace Cadenza.Infrastructure.Persistence;

// Stores a single profile claim in the catalog and verifies it before schema changes.
public sealed class SqlCatalogWriterAdmission(
    IDbContextFactory<CadenzaDbContext> dbContextFactory,
    WindowsCatalogWriterProfile profile) : ICatalogWriterAdmission
{
    // Claims an unowned catalog for the current profile or verifies its existing writer claim.
    public Task ClaimOrVerifyAsync(CancellationToken cancellationToken = default) =>
        AdmitAsync(allowClaim: true, cancellationToken);

    // Verifies the recorded profile without creating a claim for a worker that must use its parent's admission.
    public Task VerifyExistingAsync(CancellationToken cancellationToken = default) =>
        AdmitAsync(allowClaim: false, cancellationToken);

    // Resolves the current profile, then checks or establishes the catalog's writer identity.
    private async Task AdmitAsync(bool allowClaim, CancellationToken cancellationToken)
    {
        var profileId = allowClaim
            ? await profile.GetOrCreateAsync(cancellationToken)
            : await profile.ReadExistingAsync(cancellationToken);
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (allowClaim)
        {
            await CreateDatabaseIfMissingAsync(context, cancellationToken);
        }

        var connection = (SqlConnection)context.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken);
        var existingOwner = await ReadOwnerAsync(connection, null, cancellationToken);
        if (existingOwner.HasValue)
        {
            EnsureOwner(existingOwner.Value, profileId);
            return;
        }

        if (!allowClaim)
        {
            throw new CatalogWriterAdmissionException(
                "This catalog has no Cadenza writer profile yet. Open Cadenza interactively to adopt the catalog before starting a scan.");
        }

        await ClaimAsync(connection, profileId, cancellationToken);
    }

    private static async Task CreateDatabaseIfMissingAsync(
        CadenzaDbContext context,
        CancellationToken cancellationToken)
    {
        var creator = context.GetService<IRelationalDatabaseCreator>();
        if (await creator.ExistsAsync(cancellationToken))
        {
            return;
        }

        var masterSettings = new SqlConnectionStringBuilder(context.Database.GetDbConnection().ConnectionString)
        {
            InitialCatalog = "master",
            AttachDBFilename = string.Empty,
            Pooling = false
        };
        // A missing catalog cannot host its own lock. Use a short master session
        // to serialize provisioning, including connection aliases to this server.
        await using var masterConnection = new SqlConnection(masterSettings.ConnectionString);
        await masterConnection.OpenAsync(cancellationToken);
        await AcquireLockAsync(masterConnection, null, "Cadenza.CatalogProvisioning", cancellationToken);
        if (!await creator.ExistsAsync(cancellationToken))
        {
            await creator.CreateAsync(cancellationToken);
        }
    }

    private static async Task<Guid?> ReadOwnerAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // The table is bootstrapped before EF migrations, so defer compiling its query until it exists.
        command.CommandText = """
            IF OBJECT_ID(N'dbo.CadenzaCatalogWriter', N'U') IS NOT NULL
                EXEC sys.sp_executesql N'SELECT [ProfileId] FROM [dbo].[CadenzaCatalogWriter] WHERE [Id] = 1';
            """;
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is Guid owner ? owner : null;
    }

    private static async Task ClaimAsync(
        SqlConnection connection,
        Guid profileId,
        CancellationToken cancellationToken)
    {
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await AcquireLockAsync(connection, transaction, "Cadenza.CatalogWriter", cancellationToken);
        var owner = await ReadOwnerAsync(connection, transaction, cancellationToken);
        if (owner.HasValue)
        {
            EnsureOwner(owner.Value, profileId);
        }
        else
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                IF OBJECT_ID(N'dbo.CadenzaCatalogWriter', N'U') IS NULL
                    CREATE TABLE [dbo].[CadenzaCatalogWriter]
                    (
                        [Id] tinyint NOT NULL PRIMARY KEY CHECK ([Id] = 1),
                        [ProfileId] uniqueidentifier NOT NULL
                    );
                """;
            await command.ExecuteNonQueryAsync(cancellationToken);
            command.CommandText = """
                INSERT INTO [dbo].[CadenzaCatalogWriter] ([Id], [ProfileId])
                VALUES (1, @profileId);
                """;
            command.Parameters.Add("@profileId", SqlDbType.UniqueIdentifier).Value = profileId;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task AcquireLockAsync(
        SqlConnection connection,
        SqlTransaction? transaction,
        string resource,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = @owner,
                @LockTimeout = 10000;
            SELECT @result;
            """;
        command.Parameters.Add("@resource", SqlDbType.NVarChar, 255).Value = resource;
        command.Parameters.Add("@owner", SqlDbType.VarChar, 32).Value = transaction is null ? "Session" : "Transaction";
        if (await command.ExecuteScalarAsync(cancellationToken) is not int lockResult || lockResult < 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new CatalogWriterAdmissionException(
                "Cadenza could not acquire the catalog writer claim. Wait for the other startup to finish and try again.");
        }

    }

    private static void EnsureOwner(Guid owner, Guid profileId)
    {
        if (owner != profileId)
        {
            throw new CatalogWriterAdmissionException(
                "Another Cadenza workstation profile owns this catalog. Use the owning profile, "
                + "or use Database Setup to select a new catalog and restore a native backup there. "
                + "Resolve any unfinished folder operations from the owning profile first.");
        }
    }
}
