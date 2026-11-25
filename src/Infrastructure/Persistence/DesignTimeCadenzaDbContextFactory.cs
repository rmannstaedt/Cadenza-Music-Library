using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Cadenza.Infrastructure.Configuration;

namespace Cadenza.Infrastructure.Persistence;

// Supplies EF tooling with design-time SQL configuration independently of the interactive workstation profile.
public sealed class DesignTimeCadenzaDbContextFactory : IDesignTimeDbContextFactory<CadenzaDbContext>
{
    // Resolves tool-local settings and applies the same SQL provider configuration used by the model.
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
