using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Cadenza.Infrastructure.Configuration;

namespace Cadenza.Infrastructure.Persistence;

public sealed class DesignTimeCadenzaDbContextFactory : IDesignTimeDbContextFactory<CadenzaDbContext>
{
    public CadenzaDbContext CreateDbContext(string[] args)
    {
        var settings = new SqlConnectionSettings(new UserConfigurationFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));
        var connectionString = settings.Resolve(migratePlaintext: false) ?? SqlConnectionSettings.LocalDefault;

        var optionsBuilder = new DbContextOptionsBuilder<CadenzaDbContext>();
        optionsBuilder.UseSqlServer(
            connectionString,
            sqlServerOptions => sqlServerOptions
                .UseCompatibilityLevel(CadenzaDbContext.SqlServerCompatibilityLevel)
                .EnableRetryOnFailure());

        return new CadenzaDbContext(optionsBuilder.Options);
    }
}
