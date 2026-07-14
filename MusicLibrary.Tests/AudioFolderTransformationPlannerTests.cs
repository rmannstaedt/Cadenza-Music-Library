using FluentAssertions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Tests;

public sealed class AudioFolderTransformationPlannerTests
{
    private static readonly DateTime InventoryTime = new(2026, 7, 14, 12, 0, 0, DateTimeKind.Utc);
    private readonly AudioFolderTransformationPlanner planner = new(
        new AudioFolderNameParser(),
        new AudioFolderNameFormatter());

    [Theory]
    [InlineData("0006 Album", AudioFolderTransformationTarget.TrailingHash, "Album #0006")]
    [InlineData("Album #0006", AudioFolderTransformationTarget.Leading, "0006 Album")]
    [InlineData("Album (0006)", AudioFolderTransformationTarget.TrailingHash, "Album #0006")]
    [InlineData("0006a Album", AudioFolderTransformationTarget.TrailingHash, "Album #0006a")]
    public void Creates_forward_reverse_compatibility_and_suffix_plans(
        string sourceFolder,
        AudioFolderTransformationTarget target,
        string expectedTargetFolder)
    {
        var fixture = CreateFixture(sourceFolder);

        var plan = CreatePlan(fixture.State, [fixture.Selection], [fixture.Inspection], target);

        var entry = plan.Entries.Should().ContainSingle().Which;
        entry.IsAccepted.Should().BeTrue();
        entry.TargetRelativePath.Should().Be(Path.Combine("Composer", expectedTargetFolder));
        entry.CatalogDiscId.Should().Be(10);
        entry.PhysicalFilePaths.Should().Equal("01 - Movement.flac", Path.Combine("Parts", "02 - Finale.flac"));
        entry.InventoryFingerprint.Should().HaveLength(64);
        entry.EntryId.Should().HaveLength(24);
    }

    [Fact]
    public void Rejects_no_op_collision_changed_inventory_reparse_and_ambiguous_identity()
    {
        var noOp = CreateFixture("Album #0006");
        var collision = CreateFixture("0006 Album", siblingNames: ["0006 Album", "Album #0006"]);
        var changed = CreateFixture("0006 Album");
        var changedInspection = changed.Inspection with
        {
            Inventory = [new AudioFolderInventoryEntry("01 - Movement.flac", false, 100, InventoryTime)]
        };
        var reparse = CreateFixture("0006 Album", containsReparsePoint: true);
        var ambiguous = CreateFixture("0006 Album #0007", observedDiscIndex: 6);

        CreatePlan(noOp.State, [noOp.Selection], [noOp.Inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single().RejectionReason.Should().Contain("already uses");
        CreatePlan(collision.State, [collision.Selection], [collision.Inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single().RejectionReason.Should().Contain("target folder already exists");
        CreatePlan(changed.State, [changed.Selection], [changedInspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single().RejectionReason.Should().Contain("differs from the last-known SQL inventory");
        CreatePlan(reparse.State, [reparse.Selection], [reparse.Inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single().RejectionReason.Should().Contain("reparse point");
        CreatePlan(ambiguous.State, [ambiguous.Selection], [ambiguous.Inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single().RejectionReason.Should().Contain("more than one catalog identity token");
    }

    [Fact]
    public void Deduplicates_repeated_physical_folder_selections()
    {
        var fixture = CreateFixture("0006 Album");

        var plan = CreatePlan(
            fixture.State,
            [fixture.Selection, fixture.Selection with { SourceRelativePath = fixture.Selection.SourceRelativePath.ToUpperInvariant() }],
            [fixture.Inspection],
            AudioFolderTransformationTarget.TrailingHash);

        plan.Entries.Should().ContainSingle();
    }

    [Fact]
    public void Lists_every_affected_physical_file_while_reconciling_flac_inventory_with_sql()
    {
        var fixture = CreateFixture("0006 Album");
        var inspection = fixture.Inspection with
        {
            Inventory = fixture.Inspection.Inventory
                .Append(new AudioFolderInventoryEntry("disc notes.txt", false, 42, InventoryTime))
                .ToArray()
        };

        var entry = CreatePlan(
            fixture.State, [fixture.Selection], [inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single();

        entry.IsAccepted.Should().BeTrue();
        entry.PhysicalFilePaths.Should().Contain("disc notes.txt");
    }

    [Fact]
    public void Rejects_duplicate_sql_observations_instead_of_guessing()
    {
        var fixture = CreateFixture("0006 Album");
        var state = fixture.State with
        {
            DiscLocations = fixture.State.DiscLocations
                .Append(fixture.State.DiscLocations.Single())
                .ToArray()
        };

        var entry = CreatePlan(
            state, [fixture.Selection], [fixture.Inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single();

        entry.IsAccepted.Should().BeFalse();
        entry.RejectionReason.Should().Contain("multiple observations");
    }

    [Fact]
    public void Rejects_both_nested_selected_folders()
    {
        var parent = CreateFixture("0006 Album");
        var childRelativePath = Path.Combine(parent.Selection.SourceRelativePath, "0007 Nested");
        var childLocation = new AudioDiscLocationObservation(
            parent.Root.Key, childRelativePath, 7, null, AudioFolderNamingFormat.Leading,
            AudioLocationStatus.Known, 11, InventoryTime, InventoryTime);
        var childFile = new AudioFileLocationObservation(
            childLocation, "01 - Nested.flac", 1, AudioLocationStatus.Known, InventoryTime, InventoryTime);
        var childInspection = new AudioFolderTransformationInspection(
            parent.Root.Key, childRelativePath, true, true, false, ["0007 Nested"],
            [new AudioFolderInventoryEntry("01 - Nested.flac", false, 20, InventoryTime)]);
        var state = parent.State with
        {
            CatalogTracks = parent.State.CatalogTracks.Append(
                new AudioCatalogTrack(11, 7, "Nested", 101, 1, "Nested", "Neoclassical")).ToArray(),
            DiscLocations = parent.State.DiscLocations.Append(childLocation).ToArray(),
            AudioFileLocations = parent.State.AudioFileLocations.Append(childFile).ToArray()
        };

        var plan = CreatePlan(
            state,
            [parent.Selection, new AudioFolderTransformationSelection(parent.Root.Key, childRelativePath)],
            [parent.Inspection, childInspection],
            AudioFolderTransformationTarget.TrailingHash);

        plan.Entries.Should().HaveCount(2).And.OnlyContain(entry => !entry.IsAccepted);
        plan.Entries.Should().OnlyContain(entry => entry.RejectionReason.Contains("nested disc folders"));
    }

    [Fact]
    public void Warns_for_legacy_long_paths_and_rejects_the_extended_windows_limit()
    {
        var warningPath = Path.Combine(new string('a', 180), new string('b', 80) + ".flac");
        var warning = CreateFixture("0006 Album", physicalFiles: [warningPath]);
        var hugePath = string.Join(Path.DirectorySeparatorChar,
            Enumerable.Repeat(new string('c', 200), 170)) + ".flac";
        var rejected = CreateFixture("0006 Album", physicalFiles: [hugePath]);

        var warningEntry = CreatePlan(
            warning.State, [warning.Selection], [warning.Inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single();
        var rejectedEntry = CreatePlan(
            rejected.State, [rejected.Selection], [rejected.Inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single();

        warningEntry.IsAccepted.Should().BeTrue();
        warningEntry.Warnings.Should().ContainSingle(message => message.Contains("260 characters"));
        rejectedEntry.IsAccepted.Should().BeFalse();
        rejectedEntry.RejectionReason.Should().Contain("32767-character path limit");
    }

    [Fact]
    public void Rejects_source_or_target_outside_the_configured_root()
    {
        var fixture = CreateFixture("0006 Album", isWithinRoot: false);

        var entry = CreatePlan(
            fixture.State, [fixture.Selection], [fixture.Inspection], AudioFolderTransformationTarget.TrailingHash)
            .Entries.Single();

        entry.IsAccepted.Should().BeFalse();
        entry.RejectionReason.Should().Contain("escapes its configured storage root");
    }

    private AudioFolderTransformationPlan CreatePlan(
        AudioLocationSnapshotState state,
        IReadOnlyCollection<AudioFolderTransformationSelection> selections,
        IReadOnlyCollection<AudioFolderTransformationInspection> inspections,
        AudioFolderTransformationTarget target) =>
        planner.CreatePlan(state, selections, inspections, target, Guid.Parse("11111111-1111-1111-1111-111111111111"), InventoryTime);

    private static Fixture CreateFixture(
        string sourceFolder,
        IReadOnlyCollection<string>? siblingNames = null,
        IReadOnlyCollection<string>? physicalFiles = null,
        bool containsReparsePoint = false,
        bool isWithinRoot = true,
        int observedDiscIndex = 6)
    {
        var root = new AudioStorageRoot(
            "NeoclassicalMusic", "MUSIC", @"C:\Music\NEOCLASSICAL",
            AudioStorageRootRole.Curated, 0);
        var sourceRelativePath = Path.Combine("Composer", sourceFolder);
        var location = new AudioDiscLocationObservation(
            root.Key,
            sourceRelativePath,
            observedDiscIndex,
            sourceFolder.StartsWith("0006a", StringComparison.Ordinal) ? 'a' : null,
            NamingFormat(sourceFolder),
            AudioLocationStatus.Known,
            10,
            InventoryTime,
            InventoryTime);
        var files = physicalFiles ?? ["01 - Movement.flac", Path.Combine("Parts", "02 - Finale.flac")];
        var inventory = files
            .Select(path => new AudioFolderInventoryEntry(path, false, 100, InventoryTime))
            .ToArray();
        var state = new AudioLocationSnapshotState(
            InventoryTime,
            [root],
            [new AudioCatalogTrack(10, observedDiscIndex, "Album", 100, 1, "Movement", "Neoclassical")],
            [location],
            files.Select((path, index) => new AudioFileLocationObservation(
                location, path, index + 1, AudioLocationStatus.Known, InventoryTime, InventoryTime)).ToArray());
        var inspection = new AudioFolderTransformationInspection(
            root.Key,
            sourceRelativePath,
            true,
            isWithinRoot,
            containsReparsePoint,
            siblingNames ?? [sourceFolder],
            inventory);
        return new Fixture(
            root,
            state,
            new AudioFolderTransformationSelection(root.Key, sourceRelativePath),
            inspection);
    }

    private static AudioFolderNamingFormat NamingFormat(string sourceFolder) =>
        sourceFolder.Contains(" (", StringComparison.Ordinal)
            ? AudioFolderNamingFormat.LegacyParenthetical
            : sourceFolder.StartsWith("0006", StringComparison.Ordinal)
                ? AudioFolderNamingFormat.Leading
                : AudioFolderNamingFormat.TrailingHash;

    private sealed record Fixture(
        AudioStorageRoot Root,
        AudioLocationSnapshotState State,
        AudioFolderTransformationSelection Selection,
        AudioFolderTransformationInspection Inspection);
}
