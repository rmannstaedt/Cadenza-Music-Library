using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Exercises writer adoption and refusal in disposable SQL Server catalogs and local profiles.
public sealed class CatalogWriterAdmissionTests
{
    [Fact]
    public async Task Competing_profiles_can_create_only_one_owner_for_the_same_catalog()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = new WriterFixture();
        var first = fixture.CreateAdmission("first");
        var second = fixture.CreateAdmission("second", useAlternateConnectionString: true);

        var adopted = await Task.WhenAll(
            TryClaimAsync(first, cancellationToken),
            TryClaimAsync(second, cancellationToken));

        adopted.Count(result => result).Should().Be(1);
        var ownerDirectory = adopted[0] ? "first" : "second";
        var otherDirectory = adopted[0] ? "second" : "first";
        await fixture.CreateAdmission(ownerDirectory, useAlternateConnectionString: !adopted[0])
            .VerifyExistingAsync(cancellationToken);

        var reopenFromOtherProfile = () =>
            fixture.CreateAdmission(otherDirectory).VerifyExistingAsync(cancellationToken);
        await reopenFromOtherProfile.Should().ThrowAsync<CatalogWriterAdmissionException>()
            .WithMessage("*Another Cadenza workstation profile*");
    }

    [Fact]
    public async Task Worker_cannot_adopt_a_catalog_and_non_owner_is_refused_before_migrations()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = new WriterFixture();
        await using var context = fixture.Factory.CreateDbContext();
        await context.GetService<IRelationalDatabaseCreator>().CreateAsync(cancellationToken);
        var worker = fixture.CreateAdmission("other-profile");

        var startUnownedWorker = () => worker.VerifyExistingAsync(cancellationToken);
        await startUnownedWorker.Should().ThrowAsync<CatalogWriterAdmissionException>()
            .WithMessage("*no Cadenza writer profile*");

        var owner = fixture.CreateAdmission("owner");
        await owner.ClaimOrVerifyAsync(cancellationToken);
        var refusedMigration = () =>
            fixture.CreateMigrator("other-profile").MigrateAsync(cancellationToken);
        await refusedMigration.Should().ThrowAsync<CatalogWriterAdmissionException>()
            .WithMessage("*Another Cadenza workstation profile*");
        (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Should().BeEmpty();

        await fixture.CreateMigrator("owner").MigrateAsync(cancellationToken);
        (await context.Database.GetPendingMigrationsAsync(cancellationToken)).Should().BeEmpty();
        await fixture.CreateAdmission("owner").VerifyExistingAsync(cancellationToken);
    }

    private static async Task<bool> TryClaimAsync(
        ICatalogWriterAdmission admission,
        CancellationToken cancellationToken)
    {
        try
        {
            await admission.ClaimOrVerifyAsync(cancellationToken);
            return true;
        }
        catch (CatalogWriterAdmissionException exception)
            when (exception.Message.StartsWith("Another Cadenza workstation profile", StringComparison.Ordinal))
        {
            return false;
        }
    }

    // Gives each test its own database and per-profile directories.
    private sealed class WriterFixture : IAsyncDisposable
    {
        private readonly DirectoryInfo profileRoot = Directory.CreateTempSubdirectory("CadenzaWriterProfiles-");
        private readonly string catalog = "CadenzaWriterAdmissionTests_" + Guid.NewGuid().ToString("N");

        public WriterFixture() => Factory = CreateFactory(useAlternateConnectionString: false);

        public IDbContextFactory<CadenzaDbContext> Factory { get; }

        public SqlCatalogWriterAdmission CreateAdmission(string profileName, bool useAlternateConnectionString = false) =>
            new(CreateFactory(useAlternateConnectionString), new WindowsCatalogWriterProfile(ProfilePath(profileName)));

        public EfCoreMusicDatabaseMigrator CreateMigrator(string profileName) =>
            new(Factory, CreateAdmission(profileName), new AudioLocationOperationAdmission(
                new WindowsAudioLocationOperationLock(ProfilePath(profileName)),
                new AudioFolderOperationRepository(Factory)));

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var context = Factory.CreateDbContext();
                await context.Database.EnsureDeletedAsync();
            }
            finally
            {
                profileRoot.Delete(recursive: true);
            }
        }

        private string ProfilePath(string profileName) => Path.Combine(profileRoot.FullName, profileName);

        private FixtureDbContextFactory CreateFactory(bool useAlternateConnectionString)
        {
            var connectionString = useAlternateConnectionString
                ? $@"Data Source=(localdb)\MSSQLLocalDB;Initial Catalog={catalog};Integrated Security=SSPI;Encrypt=False"
                : $@"Server=(localdb)\MSSQLLocalDB;Database={catalog};Trusted_Connection=True;Encrypt=False";
            var options = new DbContextOptionsBuilder<CadenzaDbContext>()
                .UseSqlServer(connectionString)
                .Options;
            return new FixtureDbContextFactory(options);
        }
    }

    // Creates SQL contexts bound only to the disposable fixture catalog.
    private sealed class FixtureDbContextFactory(DbContextOptions<CadenzaDbContext> options)
        : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options);
    }
}
