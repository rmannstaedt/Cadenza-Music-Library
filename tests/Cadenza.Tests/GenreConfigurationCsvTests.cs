using System.Text;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Import;
using FluentAssertions;

namespace Cadenza.Tests;

// Verifies the configuration file contract independently from SQL and desktop file pickers.
public sealed class GenreConfigurationCsvTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("Cadenza-GenreCsv-");

    [Fact]
    public async Task Export_contains_only_active_paths_and_resorting_rows_leaves_the_catalog_unchanged()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var csv = new GenreConfigurationCsv();
        var first = new GenreDefinition(new TrackGenre("test-one"), "=Äria; \"琴\"", GenreType.Composition,
            GenreCreditPolicy.RequireComposerOrPerformer);
        var second = new GenreDefinition(new TrackGenre("test-two"), "'Second", GenreType.Disc, GenreCreditPolicy.AllowBlank);
        var singleCharacter = new GenreDefinition(new TrackGenre("single-letter"), "X", GenreType.Disc, GenreCreditPolicy.AllowBlank);
        var old = new GenreDefinition(new TrackGenre("test-old"), "Former", GenreType.Disc, GenreCreditPolicy.AllowBlank, true);
        var spacer = GenreNavigationEntry.ForSpacer(Guid.NewGuid(), "◆");
        GenreNavigationEntry[] layout =
        [
            GenreNavigationEntry.ForGenre(second.Key), spacer,
            GenreNavigationEntry.ForGenre(first.Key), GenreNavigationEntry.ForGenre(singleCharacter.Key)
        ];
        var labels = new AudioTierLabels("CURATED", "NEW", "@Archive");
        var catalog = new GenreCatalogSnapshot([first, second, singleCharacter, old], labels, layout);
        AudioStorageBinding[] bindings =
        [
            new(new AudioStorageRoot("one", "", @"D:\Audio\Äria; 琴", AudioStorageRootRole.Curated, 0) { GenreKey = first.Key }, true),
            new(new AudioStorageRoot("two", "", @"D:\Audio\Second Path", AudioStorageRootRole.Secondary, 0) { GenreKey = first.Key }, true),
            new(new AudioStorageRoot("three", "", @"D:\Audio\Second", AudioStorageRootRole.Staging, 2) { GenreKey = second.Key }, true),
            new(new AudioStorageRoot("intake", "", @"D:\-incoming-", AudioStorageRootRole.Staging, 2), true),
            new(new AudioStorageRoot("former", "", @"D:\Former", AudioStorageRootRole.Secondary, 1) { GenreKey = old.Key }, false)
        ];
        var path = Path.Combine(directory.FullName, "configuration.csv");
        var saved = new GenreConfigurationInventory(catalog, bindings);
        await csv.WriteAsync(path, saved, cancellation);

        var raw = await File.ReadAllBytesAsync(path, cancellation);
        raw.AsSpan(0, 3).ToArray().Should().Equal(Encoding.UTF8.GetPreamble());
        var lines = await File.ReadAllLinesAsync(path, cancellation);
        lines.Should().HaveCount(5);
        lines[0].Should().Be("\"TierName\";\"GenreName\";\"SourcePath\"");
        lines[1].Should().StartWith("\"'@Archive\";");
        lines[2].Should().Contain("\"'=Äria; \"\"琴\"\"\"");
        lines[3].Should().Be("\"NEW\";\"\";\"D:\\-incoming-\"");
        lines[4].Should().Be("\"NEW\";\"''Second\";\"D:\\Audio\\Second\"");
        lines.Should().NotContain(row => row.Contains("test-one") || row.Contains("D:\\Former"));
        await File.WriteAllLinesAsync(path, lines.Skip(1).Reverse().Prepend(lines[0]), Encoding.UTF8, cancellation);

        var imported = await csv.ReadAsync(path, cancellation);
        var draft = GenreConfigurationImportPlanner.Prepare(path, imported, catalog);
        draft.UnmatchedTierNames.Should().BeEmpty();
        var desired = GenreConfigurationImportPlanner.Resolve(draft, new Dictionary<string, AudioStorageRootRole>());
        desired.Genres.Should().BeEquivalentTo(new[] { first, second, singleCharacter });
        desired.TierLabels.Should().Be(labels);
        desired.Layout.Should().Equal(layout);
        desired.Sources.Select(source => source.Folder.Path).Should().BeEquivalentTo(
            bindings.Where(binding => binding.IsEnabled).Select(binding => binding.Root.RootPath));
        desired.Sources.Single(source => source.Folder.Path == @"D:\-incoming-").Genre.Should().BeNull();
        GenreConfigurationPlanner.Prepare(Guid.NewGuid(), desired, saved, []).HasChanges.Should().BeFalse();
        (await csv.ReadFingerprintAsync(path, cancellation)).Should().Be(imported.Fingerprint);
    }

    [Fact]
    public async Task Comma_csv_matches_existing_genres_by_name_and_requires_all_unmatched_tiers()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var csv = new GenreConfigurationCsv();
        var path = Path.Combine(directory.FullName, "ordered.csv");
        await File.WriteAllTextAsync(path, """
            TierName,GenreName,SourcePath
            ,,
            prime,classical,"D:\Audio\Classical; Main"

            NEW,Folk,D:\Audio\Folk
            OFFSITE,Classical,D:\Audio\Classical 2
            offsite,,D:\Unfiled
            ,,D:\Intake
            """, cancellation);

        var catalog = GenreCatalogSnapshot.Default;
        var draft = GenreConfigurationImportPlanner.Prepare(path, await csv.ReadAsync(path, cancellation), catalog);
        draft.UnmatchedTierNames.Should().Equal("OFFSITE", "");
        var mappings = new Dictionary<string, AudioStorageRootRole> { ["offsite"] = AudioStorageRootRole.Secondary };
        var incomplete = () => GenreConfigurationImportPlanner.Resolve(draft, mappings);
        incomplete.Should().Throw<InvalidOperationException>().WithMessage("*each unmatched tier name*");
        mappings[""] = AudioStorageRootRole.Staging;
        mappings["PRIME"] = AudioStorageRootRole.Secondary;
        incomplete.Should().Throw<InvalidOperationException>();
        mappings.Remove("PRIME");

        var desired = GenreConfigurationImportPlanner.Resolve(draft, mappings);
        desired.TierLabels.Should().Be(catalog.TierLabels);
        desired.Genres.Should().BeEquivalentTo(catalog.Active);
        desired.Layout.Should().Equal(catalog.NavigationLayout);
        desired.Sources.Should().BeEquivalentTo(new GenreConfigurationSource[]
        {
            new(TrackGenre.Classical, new(@"D:\Audio\Classical; Main", AudioStorageRootRole.Curated)),
            new(TrackGenre.Classical, new(@"D:\Audio\Classical 2", AudioStorageRootRole.Secondary)),
            new(TrackGenre.Folk, new(@"D:\Audio\Folk", AudioStorageRootRole.Staging)),
            new(null, new(@"D:\Unfiled", AudioStorageRootRole.Secondary)),
            new(null, new(@"D:\Intake", AudioStorageRootRole.Staging))
        });
    }

    [Fact]
    public async Task Duplicate_paths_have_a_row_number_and_invalid_csv_cannot_start_a_review()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var csv = new GenreConfigurationCsv();
        var path = Path.Combine(directory.FullName, "invalid.csv");
        const string header = "TierName;GenreName;SourcePath";
        await File.WriteAllLinesAsync(path, [header, @"NEW;;D:\Intake", @"PRIME;Folk;D:\INTAKE\"], cancellation);
        var draft = GenreConfigurationImportPlanner.Prepare(path, await csv.ReadAsync(path, cancellation), GenreCatalogSnapshot.Default);
        var resolve = () => GenreConfigurationImportPlanner.Resolve(draft, new Dictionary<string, AudioStorageRootRole>());
        resolve.Should().Throw<InvalidDataException>().WithMessage("CSV row 3.*more than once*");

        var read = () => csv.ReadAsync(path, cancellation);
        await File.WriteAllTextAsync(path, "", cancellation);
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("CSV row 1.*TierName, GenreName and SourcePath*");
        await File.WriteAllTextAsync(path, header + "\r\n\"unclosed", cancellation);
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("CSV row 2.*");
        await File.WriteAllLinesAsync(path, ["TierKey;GenreKey;SourcePath", @"NEW;;D:\Intake"], cancellation);
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("CSV row 1.*TierName, GenreName and SourcePath*");
    }

    [Fact]
    public async Task Rows_require_a_folder_path_and_named_genres_must_already_exist()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var csv = new GenreConfigurationCsv();
        var path = Path.Combine(directory.FullName, "paths.csv");
        const string header = "TierName;GenreName;SourcePath";
        var read = () => csv.ReadAsync(path, cancellation);
        foreach (var row in new[] { ";*;", ";Folk;", "PRIME;;" })
        {
            await File.WriteAllLinesAsync(path, [header, row], cancellation);
            await read.Should().ThrowAsync<InvalidDataException>().WithMessage("CSV row 2.*SourcePath*");
        }

        await File.WriteAllLinesAsync(path, [header, @"PRIME;New genre;D:\Audio\Browse"], cancellation);
        var draft = GenreConfigurationImportPlanner.Prepare(path, await csv.ReadAsync(path, cancellation), GenreCatalogSnapshot.Default);
        var resolve = () => GenreConfigurationImportPlanner.Resolve(draft, new Dictionary<string, AudioStorageRootRole>());
        resolve.Should().Throw<InvalidDataException>().WithMessage("CSV row 2.*Genre 'New genre'*Manage Genres*");
    }

    [Fact]
    public async Task Failed_export_preserves_the_previous_file_and_removes_its_staged_output()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var csv = new GenreConfigurationCsv();
        var path = Path.Combine(directory.FullName, "protected.csv");
        await File.WriteAllTextAsync(path, "previous", cancellation);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var write = () => csv.WriteAsync(path, new GenreConfigurationInventory(GenreCatalogSnapshot.Default, []), cancellation);
            var error = (await write.Should().ThrowAsync<Exception>()).Which;
            error.Should().Match<Exception>(failure => failure is IOException || failure is UnauthorizedAccessException);
        }
        (await File.ReadAllTextAsync(path, cancellation)).Should().Be("previous");
        Directory.GetFiles(directory.FullName, "*.tmp").Should().BeEmpty();
    }

    public void Dispose() => directory.Delete(recursive: true);
}
