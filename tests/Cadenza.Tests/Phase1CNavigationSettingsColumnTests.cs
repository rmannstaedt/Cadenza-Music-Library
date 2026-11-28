using System.Runtime.CompilerServices;
using System.Windows.Controls;
using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;
using static Cadenza.Presentation.ViewModels.LibraryGridLayout;

namespace Cadenza.Tests;

// Checks navigation identity, per-view selection, grouping, and stored column layout through browser transitions.
public sealed class Phase1CNavigationSettingsColumnTests
{
    [Fact]
    public async Task Genre_reordering_preserves_the_selected_folder_tree_rows_and_expansion()
    {
        var settings = new FakeUserSettingsStore
        {
            UiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Baroque", "folder tree", "Baroque")
            }
        };
        var browser = CreateBrowser(new FakeQueryService(), settings);
        var initial = GenreCatalogSnapshot.Default;
        var initialRows = browser.LibraryRows;
        var before = browser.SelectedView;
        browser.NavigationItems.Single(item => item.DisplayName == "Folk").IsExpanded = true;
        var spacer = GenreNavigationEntry.ForSpacer(Guid.NewGuid());
        var layout = initial.NavigationLayout.Reverse().Prepend(spacer).ToArray();

        await browser.ApplyGenreCatalogAsync(initial.WithNavigation(layout));

        browser.NavigationItems[0].DisplayName.Should().Be("Music");
        browser.NavigationItems[1].IsSeparator.Should().BeTrue();
        browser.NavigationItems[1].Children.Should().BeEmpty();
        browser.NavigationItems[1].DisplayName.Should().Be("*");
        browser.NavigationItems.Count(item => item.IsSeparator).Should().Be(2);
        browser.NavigationItems.Single(item => item.DisplayName == "Folk").IsExpanded.Should().BeTrue();
        browser.SelectedNavigationItem!.ViewOption.Should().BeSameAs(before);
        browser.SelectedView.Should().BeSameAs(before);
        browser.LibraryRows.Should().BeSameAs(initialRows);
    }

    [Fact]
    public async Task Genre_rename_retains_the_view_key_and_type_changes_choose_the_genre_index()
    {
        var settings = new FakeUserSettingsStore
        {
            UiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Baroque", "composer - track title", "Baroque")
            }
        };
        var browser = CreateBrowser(new FakeQueryService(), settings);
        var custom = new GenreDefinition(new TrackGenre("custom-music-test"), "Test Blues",
            GenreType.Disc, GenreCreditPolicy.AllowBlank);
        var renamed = new GenreCatalogSnapshot(BuiltInGenres.Definitions.Select(genre =>
            genre.Key == TrackGenre.Baroque ? genre with { Name = "Early music" } : genre).Append(custom));
        await browser.ApplyGenreCatalogAsync(renamed);
        browser.SelectedView.Name.Should().Be("composer - track title");
        browser.SelectedView.DisplayName.Should().Be("composer - work title");
        browser.SelectedView.CategoryName.Should().Be("Music: Baroque");
        browser.SelectedView.CategoryDisplayName.Should().Be("Early music");
        browser.SelectedNavigationItem!.DisplayName.Should().Be("composer - work title");
        browser.NavigationItems.Single(item => item.DisplayName == custom.Name).Children
            .Select(item => item.DisplayName).Should().Equal("index", "folder tree", "performed by");

        var switched = new GenreCatalogSnapshot(renamed.Definitions.Select(genre =>
            genre.Key == TrackGenre.Baroque ? genre with { Type = GenreType.Disc } : genre));
        await browser.ApplyGenreCatalogAsync(switched);
        browser.SelectedView.CategoryName.Should().Be("Music: Baroque");
        browser.SelectedView.Name.Should().Be("index");
        browser.NavigationItems.Single(item => item.DisplayName == "Early music").Children
            .Select(item => item.DisplayName).Should().Equal("index", "folder tree", "performed by");
    }

    [Fact]
    public async Task Tier_navigation_uses_assigned_sources_and_restores_a_visible_music_view()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var layout = new[]
        {
            GenreNavigationEntry.ForGenre(TrackGenre.Folk),
            GenreNavigationEntry.ForSpacer(Guid.NewGuid()),
            GenreNavigationEntry.ForGenre(TrackGenre.Baroque)
        };
        var settings = new FakeUserSettingsStore
        {
            UiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Heavy Metal", "folder tree", "HeavyMetal")
            }
        };
        AudioStorageRoot[] roots =
        [
            new AudioStorageRoot("BaroqueMusic", "PRIME", @"D:\Music\Baroque", AudioStorageRootRole.Curated, 0)
                { LastFailedScanUtc = DateTime.UtcNow },
            new AudioStorageRoot("folk-1", "PRIME", @"F:\Folk", AudioStorageRootRole.Curated, 0)
                { GenreKey = TrackGenre.Folk },
            new AudioStorageRoot("folk-2", "PRIME", @"G:\Folk", AudioStorageRootRole.Curated, 0)
                { GenreKey = TrackGenre.Folk },
            new AudioStorageRoot("metal-dump", "DUMP", @"D:\Dump\Heavy Metal", AudioStorageRootRole.Secondary, 1)
                { GenreKey = TrackGenre.HeavyMetal },
            new("intake", "NEW", @"D:\Intake", AudioStorageRootRole.Staging, 2)
        ];
        var browser = CreateBrowser(new FakeQueryService(), settings, dataScope: LibraryDataScope.Prime,
            catalog: catalog.WithNavigation(layout), enabledRoots: roots);

        browser.NavigationItems.Where(item => !item.IsSeparator).Select(item => item.DisplayName)
            .Should().Equal("Music", "Folk", "Baroque");
        browser.SelectedView.Should().Match<LibraryViewOption>(view => view.CategoryName == "Music" && view.Name == "folder tree");

        await browser.SetDataScopeAsync(LibraryDataScope.SecondSort);
        browser.NavigationItems.Where(item => !item.IsSeparator).Select(item => item.DisplayName)
            .Should().Equal("Music", "Heavy Metal");
        browser.SelectedView = browser.ViewOptions.Single(view => view.GenreFilter == "HeavyMetal" && view.Name == "folder tree");

        await browser.SetDataScopeAsync(LibraryDataScope.New);
        browser.NavigationItems.Should().ContainSingle().Which.DisplayName.Should().Be("Music");
        browser.SelectedView.Should().Match<LibraryViewOption>(view => view.CategoryName == "Music" && view.Name == "folder tree");

        await browser.SetDataScopeAsync(LibraryDataScope.All);
        browser.NavigationItems.Should().Contain(item => item.DisplayName == "Heavy Metal")
            .And.Contain(item => item.DisplayName == "Techno");
    }

    [Fact]
    public void Browser_restores_saved_view_or_defaults_to_music_index()
    {
        var savedSettings = new FakeUserSettingsStore
        {
            UiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Baroque", "composer - opus", "Baroque")
            }
        };
        var invalidSettings = new FakeUserSettingsStore
        {
            UiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Missing", "index", null)
            }
        };

        var savedBrowser = CreateBrowser(new FakeQueryService(), savedSettings);
        var defaultBrowser = CreateBrowser(new FakeQueryService(), invalidSettings);

        savedBrowser.SelectedView.Should().Match<LibraryViewOption>(view =>
            view.CategoryName == "Music: Baroque"
            && view.Name == "composer - opus"
            && view.GenreFilter == "Baroque");
        defaultBrowser.SelectedView.Should().Match<LibraryViewOption>(view =>
            view.CategoryName == "Music"
            && view.Name == "index"
            && view.GenreFilter == null);
    }

    [Fact]
    public void Navigation_selection_updates_selected_view_and_expands_parent_categories()
    {
        var canRunCommand = false;
        var browser = CreateBrowser(new FakeQueryService(), canRunCommand: () => canRunCommand);
        var baroqueCategory = browser.NavigationItems.Single(item => item.Name == "Music: Baroque");

        baroqueCategory.IsSelected = true;

        browser.SelectedView.Should().Match<LibraryViewOption>(view =>
            view.CategoryName == "Music: Baroque"
            && view.Name == "index"
            && view.GenreFilter == "Baroque");
        baroqueCategory.IsExpanded.Should().BeTrue();
        baroqueCategory.Children.Single(child => child.Name == "index").IsSelected.Should().BeTrue();

        var composerOpus = baroqueCategory.Children.Single(child => child.Name == "composer - opus");
        composerOpus.IsSelected = true;

        browser.SelectedView.Should().BeSameAs(composerOpus.ViewOption);
        baroqueCategory.IsExpanded.Should().BeTrue();
        composerOpus.IsSelected.Should().BeTrue();
    }

    [Fact]
    public void Navigation_category_expansion_toggle_preserves_the_selected_child_view()
    {
        var browser = CreateBrowser(new FakeQueryService(), canRunCommand: () => false);
        var neoclassicalCategory = browser.NavigationItems.Single(item => item.Name == "Music: Neoclassical");
        var composer = neoclassicalCategory.Children.Single(child => child.Name == "composer");
        composer.IsSelected = true;
        var selectedView = browser.SelectedView;

        browser.ToggleNavigationCategoryExpansion(neoclassicalCategory);

        neoclassicalCategory.IsExpanded.Should().BeFalse();
        composer.IsSelected.Should().BeTrue();
        browser.SelectedNavigationItem.Should().BeSameAs(composer);
        browser.SelectedView.Should().BeSameAs(selectedView);
    }

    [Fact]
    public void Navigation_displays_category_names_without_music_prefix_while_preserving_keys()
    {
        var browser = CreateBrowser(new FakeQueryService(), canRunCommand: () => false);
        var baroqueCategory = browser.NavigationItems.Single(item => item.Name == "Music: Baroque");
        var modernCategory = browser.NavigationItems.Single(item => item.Name == "Music: Modern");
        var musicalCategory = browser.NavigationItems.Single(item => item.Name == "Music: Musical");

        baroqueCategory.DisplayName.Should().Be("Baroque");
        modernCategory.DisplayName.Should().Be("Modern");
        musicalCategory.DisplayName.Should().Be("Musical & Plays");
        baroqueCategory.Name.Should().Be("Music: Baroque");
        modernCategory.Name.Should().Be("Music: Modern");
        musicalCategory.Name.Should().Be("Music: Musical");
        browser.NavigationItems.Single(item => item.Name == "Music").DisplayName.Should().Be("Music");
    }

    [Fact]
    public void Navigation_genre_selectors_match_canonical_genre_names()
    {
        var browser = CreateBrowser(new FakeQueryService(), canRunCommand: () => false);

        var genreSelectorNames = browser.NavigationItems
            .Where(item => item.Name != "Music" && !item.IsSeparator)
            .Select(item => item.DisplayName);

        genreSelectorNames.Should().BeEquivalentTo(
            "Baroque",
            "Christmas",
            "Classical",
            "Classical Compilations",
            "Ethnic",
            "Folk",
            "Gregorian",
            "Heavy Metal",
            "Jazz & Neo",
            "Modern",
            "Modern Compilations",
            "Musical & Plays",
            "Neoclassical",
            "New Age",
            "Russian",
            "Singer-Songwriter",
            "Sounds & Other",
            "Techno");
    }

    [Fact]
    public void Music_navigation_places_folder_tree_immediately_after_index()
    {
        var browser = CreateBrowser(new FakeQueryService(), canRunCommand: () => false);
        var musicCategory = browser.NavigationItems.Single(item => item.Name == "Music");

        musicCategory.Children.Select(child => child.Name)
            .Should().Equal("index", "folder tree", "conductor", "orchestra", "performed by");
    }

    [Fact]
    public void Navigation_places_neoclassical_with_classical_views_before_modern_separator()
    {
        var browser = CreateBrowser(new FakeQueryService(), canRunCommand: () => false);

        browser.NavigationItems.Select(item => item.IsSeparator ? item.DisplayName : item.Name).Take(8).Should().Equal(
            "Music",
            "Music: Baroque",
            "Music: Classical",
            "Music: Classical Compilations",
            "Music: Gregorian",
            "Music: Neoclassical",
            "*",
            "Music: Christmas");

        var separator = browser.NavigationItems.Single(item => item.IsSeparator);
        separator.ViewOption.Should().BeNull();
        separator.Children.Should().BeEmpty();
    }

    [Fact]
    public void Neoclassical_uses_classical_view_set_and_layout()
    {
        var browser = CreateBrowser(new FakeQueryService(), canRunCommand: () => false);
        var classicCategory = browser.NavigationItems.Single(item => item.Name == "Music: Classical");
        var neoclassicalCategory = browser.NavigationItems.Single(item => item.Name == "Music: Neoclassical");

        neoclassicalCategory.Children.Select(child => child.Name).Should().Equal(
            classicCategory.Children.Select(child => child.Name));
        browser.NavigationItems
            .Where(item => !item.IsSeparator && item.Name.StartsWith("Music:", StringComparison.Ordinal))
            .Should().OnlyContain(category => category.Children.Select(child => child.Name)
                .Contains("folder tree", StringComparer.Ordinal));
        LibraryViewCatalog.IsClassicalCategory("Music: Neoclassical").Should().BeTrue();

        var layout = new LibraryColumnLayoutViewModel(
            FindView("Music: Neoclassical", "composer - opus", "Neoclassical"),
            new FakeUserSettingsStore(),
            _ => { });

        layout.GetVisibleColumnNames().Should().Equal(
            OpusColumnName,
            TitleColumnName,
            ConductorColumnName,
            OrchestraColumnName,
            PerformedByColumnName);
        layout.TitleColumnHeader.Should().Be("track title");
    }

    [Fact]
    public void Column_layout_returns_expected_visible_columns_per_view()
    {
        var layout = new LibraryColumnLayoutViewModel(
            FindView("Music", "index", null),
            new FakeUserSettingsStore(),
            _ => { });

        layout.GetVisibleColumnNames().Should().Equal(
            TitleColumnName,
            OpusColumnName,
            ConductorColumnName,
            OrchestraColumnName,
            PerformedByColumnName,
            GenreColumnName);
        layout.TitleColumnHeader.Should().Be("track title");

        layout.SelectView(FindView("Music: Modern", "index", "Modern"));

        layout.GetVisibleColumnNames().Should().Equal(
            DiscIndexColumnName,
            PerformedByColumnName,
            TitleColumnName);
        layout.TitleColumnHeader.Should().Be("disc title");

        layout.SelectView(FindView("Music: Baroque", "composer - opus", "Baroque"));

        layout.GetVisibleColumnNames().Should().Equal(
            OpusColumnName,
            TitleColumnName,
            ConductorColumnName,
            OrchestraColumnName,
            PerformedByColumnName);
    }

    [Fact]
    public void Column_widths_are_saved_per_view_and_small_widths_ignored()
    {
        var modernView = FindView("Music: Modern", "index", "Modern");
        var modernViewKey = "Music: Modern\\index";
        var settings = new FakeUserSettingsStore();
        settings.ColumnWidthsToLoad[modernViewKey] = new Dictionary<string, DataGridLength>
        {
            [TitleColumnName] = new DataGridLength(20),
            [PerformedByColumnName] = new DataGridLength(222)
        };
        var layout = new LibraryColumnLayoutViewModel(modernView, settings, _ => { });

        layout.GetWidth(TitleColumnName).Value.Should().Be(300);
        layout.GetWidth(PerformedByColumnName).Value.Should().Be(222);

        layout.SaveColumnWidth(TitleColumnName, 333);
        layout.SaveColumnWidth(PerformedByColumnName, MinimumStoredColumnWidth - 1);
        layout.SaveColumnWidth(OpusColumnName, 444);
        layout.SaveColumnWidth("NotAColumn", 555);

        settings.SavedColumnWidths.Should().ContainKey(modernViewKey);
        settings.SavedColumnWidths[modernViewKey][TitleColumnName].Value.Should().Be(333);
        settings.SavedColumnWidths[modernViewKey][PerformedByColumnName].Value.Should().Be(222);
        settings.SavedColumnWidths[modernViewKey].Should().NotContainKey(OpusColumnName);
    }

    [Fact]
    public async Task Browser_restores_selected_row_context_per_view_by_identity()
    {
        var firstMusicRow = Row(1, 101, "First Music Row");
        var secondMusicRow = Row(2, 102, "Second Music Row");
        var baroqueRow = Row(10, 201, "Baroque Row");
        var queryService = new FakeQueryService()
            .WithRows("index", null, new[] { firstMusicRow, secondMusicRow })
            .WithRows("composer", "Baroque", new[] { baroqueRow });
        var canRunCommand = false;
        var browser = CreateBrowser(queryService, canRunCommand: () => canRunCommand);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single(row => row.DiscId == secondMusicRow.DiscId);
        browser.SelectedView = FindView("Music: Baroque", "composer", "Baroque");
        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single(row => row.DiscId == baroqueRow.DiscId);
        browser.SelectedView = FindView("Music", "index", null);
        await browser.LoadRowsAsync();

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(secondMusicRow.DiscId);
        browser.SelectedRow.TrackId.Should().Be(secondMusicRow.TrackId);
        browser.LibraryRows.Any(row => ReferenceEquals(row, browser.SelectedRow)).Should().BeTrue();
    }

    [Fact]
    public async Task Browser_falls_back_to_first_row_when_remembered_row_no_longer_exists()
    {
        var rememberedRow = Row(1, 101, "Remembered Row");
        var fallbackRow = Row(2, 102, "Fallback Row");
        var otherViewRow = Row(10, 201, "Other View Row");
        var queryService = new FakeQueryService()
            .WithRows("index", null, new[] { rememberedRow, fallbackRow })
            .WithRows("composer", "Baroque", new[] { otherViewRow });
        var canRunCommand = false;
        var browser = CreateBrowser(queryService, canRunCommand: () => canRunCommand);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single(row => row.DiscId == rememberedRow.DiscId);
        queryService.WithRows("index", null, new[] { fallbackRow });
        browser.SelectedView = FindView("Music: Baroque", "composer", "Baroque");
        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single();
        browser.SelectedView = FindView("Music", "index", null);
        await browser.ReloadRowsAsync();

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(fallbackRow.DiscId);
    }

    [Fact]
    public async Task Browser_selects_no_row_when_returned_view_has_no_rows()
    {
        var rememberedRow = Row(1, 101, "Remembered Row");
        var otherViewRow = Row(10, 201, "Other View Row");
        var queryService = new FakeQueryService()
            .WithRows("index", null, new[] { rememberedRow })
            .WithRows("composer", "Baroque", new[] { otherViewRow });
        var canRunCommand = false;
        var browser = CreateBrowser(queryService, canRunCommand: () => canRunCommand);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single();
        queryService.WithRows("index", null, Array.Empty<LibraryViewRow>());
        browser.SelectedView = FindView("Music: Baroque", "composer", "Baroque");
        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single();
        browser.SelectedView = FindView("Music", "index", null);
        await browser.ReloadRowsAsync();

        browser.SelectedRow.Should().BeNull();
    }

    [Fact]
    public async Task Browser_catalog_replacement_reload_drops_stale_internal_identity_and_selects_first_visible_row()
    {
        var oldRow = Row(1, 101, "Old Row");
        var replacementRow = Row(50, 201, "Replacement Row");
        var queryService = new FakeQueryService()
            .WithRows("index", null, new[] { oldRow });
        var browser = CreateBrowser(queryService);
        var restoredRows = new List<LibraryViewRow>();
        browser.SelectedRowRestored += (_, row) => restoredRows.Add(row);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single();
        queryService.WithRows("index", null, new[] { replacementRow });

        await browser.ReloadRowsAfterCatalogReplacementAsync();

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(replacementRow.DiscId);
        browser.SelectedRow.TrackId.Should().Be(replacementRow.TrackId);
        restoredRows.Should().ContainSingle(row => row.DiscId == replacementRow.DiscId);
    }

    [Fact]
    public async Task Remembered_selected_row_is_not_persisted_across_browser_instances()
    {
        var row = Row(1, 101, "Session Row");
        var queryService = new FakeQueryService()
            .WithRows("index", null, new[] { row });
        var settings = new FakeUserSettingsStore();
        var firstBrowser = CreateBrowser(queryService, settings);

        await firstBrowser.LoadRowsAsync();
        firstBrowser.SelectedRow = firstBrowser.LibraryRows.Single();

        var secondBrowser = CreateBrowser(queryService, settings);
        await secondBrowser.LoadRowsAsync();

        secondBrowser.SelectedRow.Should().BeNull();
    }

    [Fact]
    public async Task Browser_raises_restored_row_event_when_returning_to_remembered_context()
    {
        var musicRow = Row(1, 101, "Music Row");
        var baroqueRow = Row(10, 201, "Baroque Row");
        var queryService = new FakeQueryService()
            .WithRows("index", null, new[] { musicRow })
            .WithRows("composer", "Baroque", new[] { baroqueRow });
        var canRunCommand = false;
        var browser = CreateBrowser(queryService, canRunCommand: () => canRunCommand);
        var restoredRows = new List<LibraryViewRow>();
        browser.SelectedRowRestored += (_, row) => restoredRows.Add(row);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single();
        browser.SelectedView = FindView("Music: Baroque", "composer", "Baroque");
        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single();
        browser.SelectedView = FindView("Music", "index", null);
        await browser.LoadRowsAsync();

        restoredRows.Should().Contain(row => row.DiscId == musicRow.DiscId);
    }

    [Fact]
    public async Task Browser_raises_restored_row_event_when_reload_selects_saved_row()
    {
        var selectedRow = Row(2, 102, "Saved Row");
        var queryService = new FakeQueryService()
            .WithRows("index", null, new[] { Row(1, 101, "First Row"), selectedRow });
        var browser = CreateBrowser(queryService);
        var restoredRows = new List<LibraryViewRow>();
        browser.SelectedRowRestored += (_, row) => restoredRows.Add(row);

        await browser.LoadRowsAsync();
        await browser.ReloadRowsAndSelectAsync(selectedRow.DiscId, selectedRow.TrackId!.Value);

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(selectedRow.DiscId);
        browser.SelectedRow.TrackId.Should().Be(selectedRow.TrackId);
        restoredRows.Should().Contain(row =>
            row.DiscId == selectedRow.DiscId
            && row.TrackId == selectedRow.TrackId);
    }

    [Fact]
    public async Task Browser_reload_after_delete_selects_next_row_in_sorted_index_view_order()
    {
        var beforeRow = Row(1, 101, "A Before Row");
        var deletedRow = Row(2, 102, "B Deleted Row");
        var afterRow = Row(3, 103, "C After Row");
        var queryService = new FakeQueryService()
            .WithRows("index", null, new[] { deletedRow, beforeRow, afterRow });
        var browser = CreateBrowser(queryService);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single(row => row.DiscId == deletedRow.DiscId);
        queryService.WithRows("index", null, new[] { beforeRow, afterRow });

        await browser.ReloadRowsAfterDeleteAsync(new DeletePlanModel(
            new[] { new DeleteTrackModel(deletedRow.TrackId!.Value, deletedRow.DiscId, deletedRow.DiscIndex, deletedRow.DiscTitle, deletedRow.Title) },
            new[] { new DeleteDiscModel(deletedRow.DiscId, deletedRow.DiscIndex, deletedRow.DiscTitle, 1) }));

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(afterRow.DiscId);
        browser.SelectedRow.TrackId.Should().Be(afterRow.TrackId);
    }

    [Fact]
    public async Task Browser_reload_after_delete_selects_next_row_in_grouped_view_order()
    {
        var beforeRow = Row(1, 101, "A Before", category: "A");
        var deletedRow = Row(2, 102, "B Deleted", category: "B");
        var afterRow = Row(3, 103, "C After", category: "C");
        var settings = new FakeUserSettingsStore
        {
            UiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Baroque", "composer - track title", "Baroque")
            }
        };
        var queryService = new FakeQueryService()
            .WithRows("composer - track title", "Baroque", new[] { deletedRow, beforeRow, afterRow });
        var browser = CreateBrowser(queryService, settings);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single(row => row.DiscId == deletedRow.DiscId);
        queryService.WithRows("composer - track title", "Baroque", new[] { beforeRow, afterRow });

        await browser.ReloadRowsAfterDeleteAsync(new DeletePlanModel(
            new[] { new DeleteTrackModel(deletedRow.TrackId!.Value, deletedRow.DiscId, deletedRow.DiscIndex, deletedRow.DiscTitle, deletedRow.Title) },
            new[] { new DeleteDiscModel(deletedRow.DiscId, deletedRow.DiscIndex, deletedRow.DiscTitle, 1) }));

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(afterRow.DiscId);
        browser.SelectedRow.TrackId.Should().Be(afterRow.TrackId);
    }

    [Fact]
    public async Task Browser_reload_after_delete_anchors_after_last_deleted_row_in_view_order()
    {
        var firstDeletedRow = Row(1, 101, "A Deleted", category: "A");
        var betweenRow = Row(2, 102, "B Between", category: "B");
        var lastDeletedRow = Row(3, 103, "C Deleted", category: "C");
        var afterRow = Row(4, 104, "D After", category: "D");
        var settings = new FakeUserSettingsStore
        {
            UiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Baroque", "composer - track title", "Baroque")
            }
        };
        var queryService = new FakeQueryService()
            .WithRows("composer - track title", "Baroque", new[] { firstDeletedRow, betweenRow, lastDeletedRow, afterRow });
        var browser = CreateBrowser(queryService, settings);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single(row => row.DiscId == firstDeletedRow.DiscId);
        queryService.WithRows("composer - track title", "Baroque", new[] { betweenRow, afterRow });

        await browser.ReloadRowsAfterDeleteAsync(new DeletePlanModel(
            new[]
            {
                new DeleteTrackModel(
                    firstDeletedRow.TrackId!.Value,
                    firstDeletedRow.DiscId,
                    firstDeletedRow.DiscIndex,
                    firstDeletedRow.DiscTitle,
                    firstDeletedRow.Title),
                new DeleteTrackModel(
                    lastDeletedRow.TrackId!.Value,
                    lastDeletedRow.DiscId,
                    lastDeletedRow.DiscIndex,
                    lastDeletedRow.DiscTitle,
                    lastDeletedRow.Title)
            },
            new[]
            {
                new DeleteDiscModel(firstDeletedRow.DiscId, firstDeletedRow.DiscIndex, firstDeletedRow.DiscTitle, 1),
                new DeleteDiscModel(lastDeletedRow.DiscId, lastDeletedRow.DiscIndex, lastDeletedRow.DiscTitle, 1)
            }));

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(afterRow.DiscId);
        browser.SelectedRow.TrackId.Should().Be(afterRow.TrackId);
    }

    [Fact]
    public async Task Browser_reload_after_delete_selects_previous_row_when_deleted_row_was_last_in_view_order()
    {
        var firstRow = Row(1, 101, "A First", category: "A");
        var beforeRow = Row(3, 103, "B Before", category: "B");
        var deletedRow = Row(2, 102, "C Deleted", category: "C");
        var settings = new FakeUserSettingsStore
        {
            UiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Baroque", "composer - track title", "Baroque")
            }
        };
        var queryService = new FakeQueryService()
            .WithRows("composer - track title", "Baroque", new[] { deletedRow, firstRow, beforeRow });
        var browser = CreateBrowser(queryService, settings);

        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows.Single(row => row.DiscId == deletedRow.DiscId);
        queryService.WithRows("composer - track title", "Baroque", new[] { firstRow, beforeRow });

        await browser.ReloadRowsAfterDeleteAsync(new DeletePlanModel(
            new[] { new DeleteTrackModel(deletedRow.TrackId!.Value, deletedRow.DiscId, deletedRow.DiscIndex, deletedRow.DiscTitle, deletedRow.Title) },
            new[] { new DeleteDiscModel(deletedRow.DiscId, deletedRow.DiscIndex, deletedRow.DiscTitle, 1) }));

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(beforeRow.DiscId);
        browser.SelectedRow.TrackId.Should().Be(beforeRow.TrackId);
    }

    private static LibraryBrowserViewModel CreateBrowser(
        ICadenzaQueryService queryService,
        FakeUserSettingsStore? settingsStore = null,
        Func<bool>? canRunCommand = null,
        LibraryDataScope dataScope = LibraryDataScope.All,
        GenreCatalogSnapshot? catalog = null,
        IReadOnlyCollection<AudioStorageRoot>? enabledRoots = null)
    {
        var rowsLoader = new LibraryRowsLoader(queryService, ImmediateUiRenderScheduler.Instance);

        return new LibraryBrowserViewModel(
            rowsLoader,
            settingsStore ?? new FakeUserSettingsStore(),
            async action => await action(),
            canRunCommand ?? (() => true),
            _ => { },
            _ => { },
            dataScope,
            catalog,
            enabledRoots);
    }

    private static LibraryViewOption FindView(string categoryName, string name, string? genreFilter)
    {
        return LibraryViewCatalog.BuildViewOptions().Single(view =>
            view.CategoryName == categoryName
            && view.Name == name
            && view.GenreFilter == genreFilter);
    }

    private static LibraryViewRow Row(
        int discId,
        int discIndex,
        string title,
        string category = "Category",
        string? subcategory = null)
    {
        return new LibraryViewRow(
            discId,
            discId * 10,
            discIndex,
            title,
            category,
            subcategory,
            title,
            null,
            null,
            null,
            null,
            "baroque");
    }

    // Supplies rows for each test view to exercise navigation and row restoration.
    private sealed class FakeQueryService : ICadenzaQueryService
    {
        private readonly Dictionary<(string ViewName, string? GenreFilter), IReadOnlyCollection<LibraryViewRow>> rowsByView = new();

        public FakeQueryService WithRows(string viewName, string? genreFilter, IEnumerable<LibraryViewRow> rows)
        {
            rowsByView[(viewName, genreFilter)] = rows.ToArray();
            return this;
        }

        public Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<DiscSummary>>(Array.Empty<DiscSummary>());
        }

        public Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string viewName,
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(GetRows(viewName, genreFilter));
        }

        public async IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string viewName,
            string? genreFilter,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var row in GetRows(viewName, genreFilter))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }

            await Task.CompletedTask;
        }

        public Task PreloadCatalogAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public void InvalidateCatalog()
        {
        }

        private IReadOnlyCollection<LibraryViewRow> GetRows(string viewName, string? genreFilter)
        {
            return rowsByView.TryGetValue((viewName, genreFilter), out var rows)
                ? rows.Select(row => row with { }).ToArray()
                : Array.Empty<LibraryViewRow>();
        }
    }

    // Retains saved UI state and independent width dictionaries for comparing layout changes.
    private sealed class FakeUserSettingsStore : IUserSettingsStore
    {
        public Dictionary<string, Dictionary<string, DataGridLength>> ColumnWidthsToLoad { get; } = new();

        public Dictionary<string, Dictionary<string, DataGridLength>> SavedColumnWidths { get; private set; } = new();

        public StoredUiState? UiState { get; set; }

        public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths()
        {
            return CloneColumnWidths(ColumnWidthsToLoad);
        }

        public void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths)
        {
            SavedColumnWidths = CloneColumnWidths(columnWidths);
        }

        public StoredUiState? LoadUiState()
        {
            return UiState;
        }

        public void SaveUiState(StoredUiState state)
        {
            UiState = state;
        }

        private static Dictionary<string, Dictionary<string, DataGridLength>> CloneColumnWidths(
            Dictionary<string, Dictionary<string, DataGridLength>> columnWidths)
        {
            return columnWidths.ToDictionary(
                viewWidths => viewWidths.Key,
                viewWidths => viewWidths.Value.ToDictionary(
                    columnWidth => columnWidth.Key,
                    columnWidth => columnWidth.Value));
        }
    }
}
