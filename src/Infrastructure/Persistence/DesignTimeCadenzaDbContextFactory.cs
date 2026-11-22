using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Cadenza.Infrastructure.Persistence;

public sealed class DesignTimeCadenzaDbContextFactory : IDesignTimeDbContextFactory<CadenzaDbContext>
{
    public CadenzaDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .Build();

        var connectionString = configuration.GetConnectionString("Cadenza")
            ?? configuration.GetConnectionString("MusicLibrary")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=Cadenza;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";

        var optionsBuilder = new DbContextOptionsBuilder<CadenzaDbContext>();
        optionsBuilder.UseSqlServer(
            connectionString,
            sqlServerOptions => sqlServerOptions
                .UseCompatibilityLevel(CadenzaDbContext.SqlServerCompatibilityLevel)
                .EnableRetryOnFailure());

        return new CadenzaDbContext(optionsBuilder.Options);
    }
}
