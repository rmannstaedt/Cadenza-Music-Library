using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.ViewModels;
using FluentAssertions;

namespace Cadenza.Tests;

// Exercises draft, review, and commit behavior without changing desktop focus.
public sealed class ManageGenresViewModelTests
{
    [Fact]
    public void Layout_draft_moves_across_genre_types_and_applies_only_the_remaining_spacers()
    {
        var catalog = GenreCatalogSnapshot.Default;
        IReadOnlyList<GenreNavigationEntry>? applied = null;
        var editor = new GenreLayoutViewModel(catalog, (expected, desired) =>
        {
            expected.Should().Equal(catalog.NavigationLayout);
            applied = desired;
            return Task.FromResult(catalog.WithNavigation(desired));
        });
        var modern = editor.Items.Single(item => item.Entry.GenreKey == TrackGenre.Modern.Key);
        editor.Move(modern, editor.Items[0], after: false);
        editor.Items[0].Should().Be(modern);
        editor.AddSpacerCommand.Execute(null);
        var added = editor.SelectedItem!;
        editor.MoveUpCommand.Execute(null);
        editor.Items[0].Should().Be(added);
        editor.SelectedItem = editor.Items.Last(item => item.Entry.SpacerId is not null);
        editor.RemoveSpacerCommand.Execute(null);
        applied.Should().BeNull();

        editor.ApplyCommand.Execute(null);
        applied.Should().StartWith(new[] { added.Entry, modern.Entry });
        applied!.Count(entry => entry.SpacerId is not null).Should().Be(1);
    }

    [Fact]
    public void Source_summary_and_edit_choices_use_the_catalog_label_with_the_saved_role()
    {
        var labels = AudioTierLabels.Default with { Secondary = "SECONDARY" };
        var catalog = new GenreCatalogSnapshot(GenreCatalogSnapshot.Default.Definitions, labels);
        var root = new AudioStorageRoot("baroque", "2nd SORT", @"D:\Audio\Baroque", AudioStorageRootRole.Secondary, 1,
            LastFailedScanUtc: DateTime.UtcNow)
        {
            GenreKey = TrackGenre.Baroque
        };
        var inventory = new GenreConfigurationInventory(catalog, [new(root, true)]);
        var editor = CreateManager(inventory, _ => throw new NotSupportedException(),
            _ => throw new NotSupportedException(), () => Task.FromResult(inventory));

        SelectGenre(editor, TrackGenre.Baroque);

        editor.SavedDetails.Should().NotContain(root.RootPath);
        editor.SavedSourceRows.Should().ContainSingle().Which.Should()
            .Be(new GenreSourceSummaryRow("SECONDARY", root.RootPath, true));
        editor.TierOptions.Should().Contain(new GenreTierOption(AudioStorageRootRole.Secondary, "SECONDARY"));
        editor.EditCommand.Execute(null);
        editor.SourceRows.Should().ContainSingle().Which.Tier.Should().Be(AudioStorageRootRole.Secondary);
    }

    [Fact]
    public void Inactive_history_groups_case_and_separator_variants_within_one_tier_and_genre()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var intake = new AudioStorageRoot("intake", "NEW", @"F:\CD-RIP\-incoming-", AudioStorageRootRole.Staging, 2);
        var inventory = new GenreConfigurationInventory(catalog,
        [
            new(intake, true),
            new(intake with { Key = "intake-1" }, false),
            new(intake with { Key = "intake-2", RootPath = @"f:\cd-rip\-Incoming-\" }, false),
            new(intake with { Key = "intake-3", Role = AudioStorageRootRole.Secondary }, false),
            new(intake with { Key = "genre-1", GenreKey = TrackGenre.Baroque }, false),
            new(intake with { Key = "genre-2", GenreKey = TrackGenre.Baroque }, false)
        ]);
        var editor = CreateManager(inventory, _ => throw new NotSupportedException(),
            _ => throw new NotSupportedException(), () => Task.FromResult(inventory));

        editor.SelectedTab = GenreManagementTab.FoldersWithoutGenre;
        editor.InactiveSourcesWithoutGenre.Split(Environment.NewLine).Should().Equal(
            $"NEW '{intake.RootPath}'", $"2nd SORT '{intake.RootPath}'");
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(intake.RootPath);

        editor.SelectedTab = GenreManagementTab.Genres;
        SelectGenre(editor, TrackGenre.Baroque);
        editor.InactiveSourceHistory.Should().Be($"NEW '{intake.RootPath}'");
        inventory.Bindings.Count(binding => !binding.IsEnabled).Should().Be(5);
    }

    [Fact]
    public void Tier_name_review_rejects_duplicate_and_reserved_names_and_applies_only_the_reviewed_change()
    {
        var saved = AudioTierLabels.Default;
        var applied = new List<AudioTierLabels>();
        var editor = new TierNamesViewModel(saved, (expected, proposal) =>
        {
            expected.Should().Be(saved);
            applied.Add(proposal);
            return Task.FromResult(new GenreCatalogSnapshot(GenreCatalogSnapshot.Default.Definitions, proposal));
        });

        editor.Secondary = " prime ";
        editor.ReviewCommand.Execute(null);
        editor.Error.Should().Contain("different name");
        editor.Secondary = "all";
        editor.ReviewCommand.Execute(null);
        editor.ApplyCommand.CanExecute(null).Should().BeFalse();
        applied.Should().BeEmpty();

        editor.Secondary = " SECONDARY ";
        editor.ReviewCommand.Execute(null);
        editor.ReviewRows.Should().ContainSingle().Which.Should().Be(new TierNameChange("2nd SORT", "SECONDARY"));
        editor.ApplyCommand.Execute(null);
        applied.Should().ContainSingle().Which.Should().Be(saved with { Secondary = "SECONDARY" });
    }

    [Fact]
    public void Folders_without_a_genre_can_be_viewed_saved_and_edited_again_in_one_session()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var saved = new AudioStorageRoot("intake", "NEW", @"F:\CD-RIP\-incoming-", AudioStorageRootRole.Staging, 2);
        var genre = new AudioStorageRoot("early", "PRIME", @"F:\Music\Baroque", AudioStorageRootRole.Curated, 0)
        {
            GenreKey = TrackGenre.Baroque
        };
        var installed = saved;
        var history = new List<AudioStorageBinding>();
        var applied = 0;
        GenreConfigurationInventory ReadSaved() => new(catalog, [new(installed, true), new(genre, true), .. history]);
        ManageGenresViewModel Open() => CreateManager(ReadSaved(),
            request => Task.FromResult(GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                new GenreChangeState(catalog, [], [installed], [genre]))), preview =>
            {
                preview.Request.Definition.Should().BeNull();
                history.Add(new AudioStorageBinding(installed, false));
                installed = installed with { Key = $"intake-{applied}", RootPath = preview.AddedSources.Single().Path };
                applied++;
                return Task.FromResult(catalog);
            }, () => Task.FromResult(ReadSaved()));

        var editor = Open();
        editor.SelectedTab = GenreManagementTab.FoldersWithoutGenre;
        editor.IsEditing.Should().BeTrue();
        editor.HasDraft.Should().BeFalse();
        editor.ReviewCommand.CanExecute(null).Should().BeFalse();
        editor.DeleteCommand.CanExecute(null).Should().BeFalse();
        editor.EditCommand.CanExecute(null).Should().BeFalse();
        editor.IsEditingGenre.Should().BeFalse();
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(saved.RootPath);
        editor.SourceRows[0].Path = @"F:\Unfiled";
        editor.CanOpenGenres.Should().BeFalse();
        editor.SelectedTab = GenreManagementTab.Genres;
        editor.SelectedTab.Should().Be(GenreManagementTab.FoldersWithoutGenre);
        editor.ReviewCommand.Execute(null);
        editor.ReviewDetails.Should().Contain(line => line.Contains(@"F:\Unfiled"));
        editor.CancelDraftCommand.Execute(null);
        applied.Should().Be(0);
        editor.CanOpenGenres.Should().BeTrue();
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(saved.RootPath);

        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(saved.RootPath);
        editor.SourceRows[0].Path = @"F:\Unfiled";
        editor.ReviewCommand.Execute(null);
        editor.ApplyCommand.Execute(null);
        applied.Should().Be(1);
        editor.SelectedTab.Should().Be(GenreManagementTab.FoldersWithoutGenre);
        editor.IsEditing.Should().BeTrue();
        editor.HasDraft.Should().BeFalse();
        editor.CanManage.Should().BeTrue();
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(@"F:\Unfiled");
        editor.InactiveSourcesWithoutGenre.Should().Contain(saved.RootPath);
        editor.ConfigurationStatus.Should().Be("Folders without a genre saved.");
        editor.ApplyCommand.CanExecute(null).Should().BeFalse();

        editor.SelectedTab = GenreManagementTab.Genres;
        SelectGenre(editor, TrackGenre.Baroque);
        editor.SavedSourceRows.Should().ContainSingle().Which.Folder.Should().Be(genre.RootPath);
        editor.EditCommand.Execute(null);
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(genre.RootPath);
        editor.CancelDraftCommand.Execute(null);
        editor.CommittedCatalog.Should().BeSameAs(catalog);

        var reopened = Open();
        reopened.SelectedTab = GenreManagementTab.FoldersWithoutGenre;
        reopened.Navigation.Items.Count(item => item.Entry.GenreKey is not null).Should().Be(catalog.Active.Count);
        reopened.SourceRows.Should().ContainSingle().Which.Path.Should().Be(@"F:\Unfiled");
    }

    [Fact]
    public void Invalid_draft_and_cancelled_review_leave_the_original_genre_and_sources_in_place()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var baroque = catalog.FindActive(TrackGenre.Baroque)!;
        var saved = new AudioStorageRoot("old", "PRIME", @"C:\Audio\Early", AudioStorageRootRole.Curated, 0)
        {
            GenreKey = baroque.Key
        };
        var other = new AudioStorageRoot("other", "2nd SORT", @"D:\Audio\Existing", AudioStorageRootRole.Secondary, 1)
        {
            GenreKey = TrackGenre.Classical
        };
        var commits = 0;
        var inventory = new GenreConfigurationInventory(catalog, [new(saved, true), new(other, true)]);
        var viewModel = CreateManager(inventory,
            request => Task.FromResult(GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                new GenreChangeState(catalog, [], [saved], [other]))
                with { SourceAvailability = new GenreSourceAvailabilityCheck(DateTime.UtcNow,
                    new HashSet<string> { other.RootPath }) }),
            _ => { commits++; return Task.FromResult(catalog); }, () => Task.FromResult(inventory));
        SelectGenre(viewModel, baroque.Key);
        viewModel.EditCommand.Execute(null);
        viewModel.Name = "Early works";
        viewModel.AddSourceCommand.Execute(null);
        viewModel.SourceRows[1].Path = saved.RootPath;
        viewModel.ReviewCommand.Execute(null);
        viewModel.Error.Should().Contain("distinct");
        viewModel.IsEditing.Should().BeTrue();
        viewModel.ApplyCommand.CanExecute(null).Should().BeFalse();

        viewModel.SourceRows[1].Path = other.RootPath;
        viewModel.ReviewCommand.Execute(null);
        viewModel.IsReviewing.Should().BeTrue();
        viewModel.ReviewDetails.Should().Contain(line => line.Contains("Deactivate 2nd SORT") && line.Contains("Classical"));
        viewModel.ReviewDetails.Should().Contain(line => line.Contains("Add PRIME") && line.Contains("currently unavailable"));
        viewModel.BackCommand.Execute(null);
        viewModel.Name.Should().Be("Early works");
        viewModel.CancelDraftCommand.Execute(null);
        viewModel.IsBrowsing.Should().BeTrue();
        commits.Should().Be(0);
        viewModel.CommittedCatalog.Should().BeNull();

        viewModel.EditCommand.Execute(null);
        viewModel.Name.Should().Be(baroque.Name);
        viewModel.SourceRows.Should().ContainSingle().Which.Path.Should().Be(saved.RootPath);
    }

    [Fact]
    public void Delete_requires_a_destination_and_applies_exactly_the_reviewed_request()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var genre = catalog.FindActive(TrackGenre.Baroque)!;
        var remaining = new GenreCatalogSnapshot(catalog.Definitions.Select(definition =>
            definition.Key == genre.Key ? definition with { IsRetired = true } : definition));
        var track = new GenreChangeTrack(13, 4, DateTime.UtcNow, string.Empty, null);
        GenreChangePreview? reviewed = null;
        GenreChangePreview? applied = null;
        var viewModel = CreateManager(new(catalog, []),
            request => Task.FromResult(reviewed = GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                new GenreChangeState(catalog, [track], [], []))),
            preview =>
            {
                applied = preview;
                return Task.FromResult(remaining);
            }, () => Task.FromResult(new GenreConfigurationInventory(remaining, [])));
        SelectGenre(viewModel, genre.Key);
        viewModel.DeleteCommand.Execute(null);
        viewModel.DeleteDestination.Should().BeNull();
        viewModel.ReviewCommand.CanExecute(null).Should().BeFalse();
        viewModel.DeleteDestinations.Should().NotContain(destination => destination.Key == genre.Key);

        viewModel.DeleteDestination = viewModel.DeleteDestinations.Single(destination => destination.Key == TrackGenre.Unassigned);
        viewModel.ReviewCommand.Execute(null);
        viewModel.ReviewDetails.Should().Contain(line => line.Contains("1 track across 1 disc") && line.Contains("Unassigned"));
        applied.Should().BeNull();
        viewModel.ApplyCommand.Execute(null);

        applied.Should().BeSameAs(reviewed);
        applied!.Request.ReassignTo.Should().Be(TrackGenre.Unassigned);
        viewModel.CommittedCatalog.Should().BeSameAs(remaining);
        viewModel.ShowSavedOverview.Should().BeTrue();
        viewModel.Navigation.Items.Should().NotContain(item => item.Entry.GenreKey == genre.Key.Key);
        viewModel.SelectedGenre!.Key.Key.Should().Be(viewModel.Navigation.Items[0].Entry.GenreKey);
    }

    [Fact]
    public void An_expired_review_stays_open_without_reporting_a_commit()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var viewModel = CreateManager(new(catalog, []),
            request => Task.FromResult(GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                new GenreChangeState(catalog, [], [], []))),
            _ => Task.FromException<GenreCatalogSnapshot>(new InvalidOperationException("The affected tracks changed. Review again.")),
            () => throw new NotSupportedException());
        viewModel.AddCommand.Execute(null);
        viewModel.Name = "Blues";
        viewModel.ReviewCommand.Execute(null);
        viewModel.ApplyCommand.Execute(null);

        viewModel.Error.Should().Contain("Review again");
        viewModel.IsReviewing.Should().BeTrue();
        viewModel.CommittedCatalog.Should().BeNull();
        viewModel.BackCommand.Execute(null);
        viewModel.Name.Should().Be("Blues");
    }

    [Fact]
    public async Task Saved_child_changes_refresh_the_overview_and_keep_the_selected_genre_by_key()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var selected = catalog.FindActive(TrackGenre.Baroque)!;
        var root = new AudioStorageRoot("early", "2nd SORT", @"D:\Audio\Early", AudioStorageRootRole.Secondary, 1)
        {
            GenreKey = selected.Key
        };
        var saved = new GenreConfigurationInventory(catalog, [new(root, true)]);
        var renamedTier = catalog.WithTierLabels(catalog.TierLabels with { Secondary = "SECONDARY" });
        var editor = CreateManager(saved, _ => throw new NotSupportedException(),
            _ => throw new NotSupportedException(), () => Task.FromResult(saved), (expected, desired) =>
            {
                expected.Should().Be(catalog.TierLabels);
                desired.Should().Be(renamedTier.TierLabels);
                saved = saved with { Catalog = renamedTier };
                return Task.FromResult(saved.Catalog);
            }, (expected, desired) =>
            {
                expected.Should().Equal(saved.Catalog.NavigationLayout);
                saved = saved with { Catalog = saved.Catalog.WithNavigation(desired) };
                return Task.FromResult(saved.Catalog);
            });
        SelectGenre(editor, selected.Key);
        editor.SelectedTab = GenreManagementTab.Tiers;
        editor.TierNames.Secondary = "SECONDARY";
        editor.CanOpenGenres.Should().BeFalse();
        editor.TierNames.ReviewCommand.Execute(null);
        editor.TierNames.ApplyCommand.Execute(null);

        editor.SelectedTab.Should().Be(GenreManagementTab.Tiers);
        editor.TierNames.HasChanges.Should().BeFalse();
        editor.Navigation.SelectedItem.Should().BeSameAs(editor.Navigation.Items.Single(item => item.Entry.GenreKey == selected.Key.Key));
        editor.SavedSourceRows.Should().ContainSingle().Which.Tier.Should().Be("SECONDARY");
        editor.ConfigurationStatus.Should().Be("Tier names saved.");
        editor.SelectedTab = GenreManagementTab.Genres;
        var folk = editor.Navigation.Items.Single(item => item.Entry.GenreKey == TrackGenre.Folk.Key);
        editor.Navigation.Move(folk, editor.Navigation.Items[0], after: false);
        saved.Catalog.NavigationLayout[0].GenreKey.Should().Be(selected.Key.Key);
        editor.AddCommand.CanExecute(null).Should().BeFalse();
        editor.Navigation.DiscardCommand.Execute(null);
        editor.Navigation.Items[0].Entry.GenreKey.Should().Be(selected.Key.Key);
        folk = editor.Navigation.Items.Single(item => item.Entry.GenreKey == TrackGenre.Folk.Key);
        editor.Navigation.Move(folk, editor.Navigation.Items[0], after: false);
        editor.Navigation.ApplyCommand.Execute(null);
        editor.Navigation.HasChanges.Should().BeFalse();
        editor.SelectedGenre!.Key.Should().Be(TrackGenre.Folk);
        editor.ConfigurationStatus.Should().Be("Genre order saved.");
        editor.AddCommand.CanExecute(null).Should().BeTrue();
        var ordered = saved.Catalog.NavigationLayout;
        SelectGenre(editor, selected.Key);

        var renamedGenre = saved.Catalog.WithDefinitions(saved.Catalog.Definitions.Select(genre =>
            genre.Key == selected.Key ? genre with { Name = "Early works" } : genre));
        saved = new GenreConfigurationInventory(renamedGenre, [new(root with { RootPath = @"D:\Audio\Early works" }, true)]);

        await editor.RunConfigurationActionAsync(() => Task.FromResult<(GenreCatalogSnapshot?, string?)>((renamedGenre, "Configuration imported.")));
        await editor.RunConfigurationActionAsync(() => Task.FromResult<(GenreCatalogSnapshot?, string?)>((null, null)));

        editor.CanManage.Should().BeTrue();
        editor.SelectedGenre.Should().BeSameAs(renamedGenre.FindActive(selected.Key));
        editor.SavedHeading.Should().Be("Early works");
        editor.SavedSourceRows.Should().ContainSingle().Which.Folder.Should().Be(@"D:\Audio\Early works");
        editor.Navigation.Items.Select(item => item.Entry).Should().Equal(ordered);
        editor.CommittedCatalog.Should().BeSameAs(renamedGenre);
        editor.CommittedResult!.EnabledRoots.Should().ContainSingle().Which.RootPath.Should().Be(@"D:\Audio\Early works");
    }

    [Fact]
    public async Task Failed_overview_reload_preserves_the_commit_and_reloads_without_applying_again()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var committed = catalog.WithTierLabels(catalog.TierLabels with { Secondary = "SECONDARY" });
        var reads = 0;
        var editor = CreateManager(new(catalog, []), _ => throw new NotSupportedException(),
            _ => throw new NotSupportedException(), () => ++reads == 1
                ? Task.FromException<GenreConfigurationInventory>(new InvalidOperationException("The catalog is temporarily unavailable."))
                : Task.FromResult(new GenreConfigurationInventory(committed, [])));
        editor.SelectedTab = GenreManagementTab.FoldersWithoutGenre;
        var writes = 0;

        await editor.RunConfigurationActionAsync(() =>
        {
            writes++;
            return Task.FromResult<(GenreCatalogSnapshot?, string?)>((committed, "Tier names saved."));
        });

        editor.CommittedCatalog.Should().BeSameAs(committed);
        editor.CommittedResult!.EnabledRoots.Should().BeNull();
        editor.ConfigurationStatus.Should().Be("Tier names saved.");
        editor.Error.Should().Contain("Could not reload the saved settings");
        editor.ShowSavedOverview.Should().BeFalse();
        editor.EditCommand.CanExecute(null).Should().BeFalse();
        editor.ReloadSavedConfigurationCommand.CanExecute(null).Should().BeTrue();

        editor.ReloadSavedConfigurationCommand.Execute(null);

        writes.Should().Be(1);
        reads.Should().Be(2);
        editor.CanManage.Should().BeTrue();
        editor.SelectedTab.Should().Be(GenreManagementTab.FoldersWithoutGenre);
        editor.IsEditing.Should().BeTrue();
        editor.Error.Should().BeNull();
        editor.TierLabels.Secondary.Should().Be("SECONDARY");
    }

    private static void SelectGenre(ManageGenresViewModel editor, TrackGenre genre) =>
        editor.Navigation.SelectedItem = editor.Navigation.Items.Single(item => item.Entry.GenreKey == genre.Key);

    private static ManageGenresViewModel CreateManager(GenreConfigurationInventory inventory,
        Func<GenreChangeRequest, Task<GenreChangePreview>> prepare, Func<GenreChangePreview, Task<GenreCatalogSnapshot>> apply,
        Func<Task<GenreConfigurationInventory>> load,
        Func<AudioTierLabels, AudioTierLabels, Task<GenreCatalogSnapshot>>? applyTierNames = null,
        Func<IReadOnlyList<GenreNavigationEntry>, IReadOnlyList<GenreNavigationEntry>, Task<GenreCatalogSnapshot>>? applyOrder = null) =>
        new(inventory, prepare, apply, load, applyTierNames ?? ((_, _) => throw new NotSupportedException()),
            applyOrder ?? ((_, _) => throw new NotSupportedException()));
}
