using System.Data;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cadenza.Infrastructure.Persistence;

// Reads the ranked projection directly so the first load avoids compiling a second EF index projection.
internal static class MusicIndexPositionedTrackQuery
{
    private const string SelectTracks = """
        SELECT t.DiscId, t.Id, t.TrackIndex, d.DiscIndex, d.Title, t.Composer, t.Opus, t.Title,
               t.Conductor, t.Orchestra, t.PerformedBy, t.Genre, p.DisplayPosition
        FROM dbo.Tracks AS t
        JOIN dbo.Discs AS d ON d.Id = t.DiscId
        LEFT JOIN dbo.MusicIndexTrackPositions AS p ON p.TrackId = t.Id AND p.DiscId = t.DiscId
            AND p.TrackLastModified = t.LastModified AND p.OrderVersion = @OrderVersion
        """;

    private const string SelectedRole = """
        WHERE EXISTS (
            SELECT 1 FROM dbo.DiscFolderLocations AS f
            JOIN dbo.AudioStorageRoots AS r ON r.Id = f.AudioStorageRootId
            WHERE f.DiscId = t.DiscId AND f.Status = N'Known' AND r.IsEnabled = 1 AND r.Role = @Role
        )
        """;

    private const string IncludeUnlocated = """
        OR NOT EXISTS (
            SELECT 1 FROM dbo.DiscFolderLocations AS f
            JOIN dbo.AudioStorageRoots AS r ON r.Id = f.AudioStorageRootId
            WHERE f.DiscId = t.DiscId AND f.Status = N'Known' AND r.IsEnabled = 1
        )
        """;

    private const string OrderBy = "ORDER BY d.DiscIndex, p.DisplayPosition, t.TrackIndex, t.Id;";

    // The caller keeps this projection and any scoped filename evidence in the same transaction.
    public static async Task<IReadOnlyList<CatalogTrackRow>> ReadAsync(
        CadenzaDbContext dbContext,
        LibraryDataScope scope,
        AudioStorageRootRole? role,
        byte[] orderVersion,
        CancellationToken cancellationToken)
    {
        var connection = (SqlConnection)dbContext.Database.GetDbConnection();
        using var command = connection.CreateCommand();
        command.Transaction = (SqlTransaction)dbContext.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandTimeout = dbContext.Database.GetCommandTimeout() ?? command.CommandTimeout;
        command.CommandText = scope switch
        {
            LibraryDataScope.All => string.Join('\n', SelectTracks, OrderBy),
            LibraryDataScope.New => string.Join('\n', SelectTracks, SelectedRole, IncludeUnlocated, OrderBy),
            _ => string.Join('\n', SelectTracks, SelectedRole, OrderBy)
        };
        command.Parameters.Add("@OrderVersion", SqlDbType.Binary, 32).Value = orderVersion;
        if (role is { } scopedRole)
        {
            command.Parameters.Add("@Role", SqlDbType.NVarChar, 32).Value = scopedRole.ToString();
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var rows = new List<CatalogTrackRow>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(new CatalogTrackRow(
                reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetString(4),
                ReadOptionalString(reader, 5), ReadOptionalString(reader, 6), reader.GetString(7),
                ReadOptionalString(reader, 8), ReadOptionalString(reader, 9), ReadOptionalString(reader, 10),
                EnumDisplay.ToTrackGenre(reader.GetString(11)), reader.IsDBNull(12) ? null : reader.GetInt32(12)));
        }

        return rows;
    }

    private static string? ReadOptionalString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
