using System.Text;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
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
    public async Task Sorted_export_round_trips_explicit_positions_unicode_paths_formula_text_and_history()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var csv = new GenreConfigurationCsv();
        var first = new GenreDefinition(new TrackGenre("test-one"), "=Äria; \"琴\"", GenreType.Composition,
            GenreCreditPolicy.RequireComposerOrPerformer);
        var second = new GenreDefinition(new TrackGenre("test-two"), "'Second", GenreType.Disc, GenreCreditPolicy.AllowBlank);
        var old = new GenreDefinition(new TrackGenre("test-old"), "Former", GenreType.Disc, GenreCreditPolicy.AllowBlank, true);
        var spacer = GenreNavigationEntry.ForSpacer(Guid.NewGuid());
        GenreNavigationEntry[] layout = [GenreNavigationEntry.ForGenre(second.Key), spacer, GenreNavigationEntry.ForGenre(first.Key)];
        var labels = new AudioTierLabels("CURATED", "NEW", "@Archive");
        var catalog = new GenreCatalogSnapshot([first, second, old], labels, layout);
        AudioStorageBinding[] bindings =
        [
            new(new AudioStorageRoot("one", "", @"D:\Audio\Äria; 琴", AudioStorageRootRole.Curated, 0) { GenreKey = first.Key }, true),
            new(new AudioStorageRoot("two", "", @"D:\Audio\Second Path", AudioStorageRootRole.Curated, 0) { GenreKey = first.Key }, true),
            new(new AudioStorageRoot("intake", "", @"D:\-incoming-", AudioStorageRootRole.Staging, 2), true),
            new(new AudioStorageRoot("former", "", @"D:\Former", AudioStorageRootRole.Secondary, 1) { GenreKey = old.Key }, false)
        ];
        var path = Path.Combine(directory.FullName, "configuration.csv");
        await csv.WriteAsync(path, new GenreConfigurationInventory(catalog, bindings), cancellation);

        var raw = await File.ReadAllBytesAsync(path, cancellation);
        raw.AsSpan(0, 3).ToArray().Should().Equal(Encoding.UTF8.GetPreamble());
        var lines = await File.ReadAllLinesAsync(path, cancellation);
        lines.Should().Contain(row => row.Contains("\"'=Äria; \"\"琴\"\"\""));
        lines.Should().Contain(row => row.Contains("\"''Second\""));
        lines.Should().Contain(row => row.Contains("\"'@Archive\""));
        lines.Should().Contain(row => row.Contains("\"History\"") && row.Contains("D:\\Former"));
        await File.WriteAllLinesAsync(path, lines.Skip(1).OrderByDescending(row => row, StringComparer.Ordinal).Prepend(lines[0]),
            Encoding.UTF8, cancellation);

        var loaded = await csv.ReadAsync(path, cancellation);
        loaded.Configuration.Genres.Should().BeEquivalentTo(new[] { first, second });
        loaded.Configuration.TierLabels.Should().Be(labels);
        loaded.Configuration.Layout.Should().Equal(layout);
        loaded.Configuration.Sources.Select(source => source.Folder.Path).Should().BeEquivalentTo(
            bindings.Where(binding => binding.IsEnabled).Select(binding => binding.Root.RootPath));
        loaded.Configuration.Sources.Single(source => source.Folder.Tier == AudioStorageRootRole.Staging).Genre.Should().BeNull();
        (await csv.ReadFingerprintAsync(path, cancellation)).Should().Be(loaded.Fingerprint);
    }

    [Fact]
    public async Task Duplicate_paths_have_a_row_number_and_header_only_files_cannot_replace_the_catalog()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var csv = new GenreConfigurationCsv();
        var path = Path.Combine(directory.FullName, "invalid.csv");
        var root = new AudioStorageRoot("intake", "", @"D:\Intake", AudioStorageRootRole.Staging, 2);
        await csv.WriteAsync(path, new GenreConfigurationInventory(GenreCatalogSnapshot.Default, [new(root, true)]), cancellation);
        var lines = await File.ReadAllLinesAsync(path, cancellation);

        await File.AppendAllLinesAsync(path, [lines[^1].Replace("Intake", "INTAKE")], cancellation);
        var read = () => csv.ReadAsync(path, cancellation);
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage($"CSV row {lines.Length + 1}.*more than once*");

        await File.WriteAllLinesAsync(path, [lines[0]], cancellation);
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("CSV row 1.*active Tier row*");
        await File.WriteAllTextAsync(path, lines[0] + "\r\n\"unclosed", cancellation);
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("CSV row 2.*");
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
