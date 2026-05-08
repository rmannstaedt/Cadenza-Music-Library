using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class DesignTimeMusicLibraryDbContextFactory : IDesignTimeDbContextFactory<MusicLibraryDbContext>
{
    public MusicLibraryDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .Build();

        var connectionString = configuration.GetConnectionString("MusicLibrary")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=MusicLibrary;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";

        var optionsBuilder = new DbContextOptionsBuilder<MusicLibraryDbContext>();
        optionsBuilder.UseSqlServer(
            connectionString,
            sqlServerOptions => sqlServerOptions.EnableRetryOnFailure());

        return new MusicLibraryDbContext(optionsBuilder.Options);
    }
}
