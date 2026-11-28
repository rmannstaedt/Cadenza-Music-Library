using System.Diagnostics;
using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Import;

namespace Cadenza.Tests;

// Drives the assembled WPF desktop with FlaUI to verify keyboard, focus, selection, and window behavior.
[Collection("WPF UI automation")]
public sealed class Phase2WpfUiAutomationTests
{
    private const string UiTestCuratedBasePath = @"C:\CadenzaUiTest\MUSIC";

    [Fact]
    public void Navigation_expander_triangle_does_not_replace_the_selected_child_view()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var navigation = FindByAutomationId(window, "NavigationTree");
        var genreLabel = WaitForText(navigation, "Neoclassical");
        var genreItem = FindTreeItemByText(navigation, "Neoclassical");
        genreItem.Expand();
        WaitForText(genreItem, "composer").Click();
        const string expectedCaption = "Search in View 'Music: Neoclassical\\composer'";
        WaitUntil(() => FindByAutomationId(window, "SearchCaption").Name == expectedCaption);

        var labelBounds = genreLabel.BoundingRectangle;
        Mouse.LeftClick(new System.Drawing.Point(
            Convert.ToInt32(labelBounds.Left - 12),
            Convert.ToInt32(labelBounds.Top + (labelBounds.Height / 2))));

        Wait.UntilInputIsProcessed();
        WaitUntil(() => genreItem.ExpandCollapseState == ExpandCollapseState.Collapsed);
        var actualCaption = FindByAutomationId(window, "SearchCaption").Name;
        genreItem.ExpandCollapseState.Should().Be(
            ExpandCollapseState.Collapsed,
            "a physical click immediately left of genre label bounds {0} should hit its triangle; current view is {1}",
            labelBounds,
            actualCaption);
        actualCaption.Should().Be(expectedCaption);
    }

    [Fact]
    public void Text_size_setting_updates_live_and_can_be_reset()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();
        var settingsButton = FindByAutomationId(window, "SettingsButton").AsButton();
        var sampleText = FindByAutomationId(window, "SearchCaption");
        var defaultHeight = sampleText.BoundingRectangle.Height;

        for (var offset = 0; offset < 4; offset++)
        {
            settingsButton.Invoke();
            var header = offset == 0 ? "Text size (default)" : $"Text size (+{offset})";
            WaitForText(desktop, header).AsMenuItem().Click();
            WaitForText(desktop, "Increase").AsMenuItem().Invoke();
        }

        WaitUntil(() => sampleText.BoundingRectangle.Height > defaultHeight);
        var increasedHeight = sampleText.BoundingRectangle.Height;

        settingsButton.Invoke();
        WaitForText(desktop, "Text size (+4)").AsMenuItem().Click();
        WaitForText(desktop, "Reset").AsMenuItem().Invoke();

        WaitUntil(() => sampleText.BoundingRectangle.Height < increasedHeight);
        sampleText.BoundingRectangle.Height.Should().Be(defaultHeight);
        settingsButton.Invoke();
        WaitForText(desktop, "Text size (default)");
    }

    [Fact]
    public void Manage_genres_updates_navigation_after_review_and_discards_a_later_draft()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();
        var navigation = FindByAutomationId(window, "NavigationTree");
        const string genre = "Acoustic Blues";
        const string discarded = "Rhythm and Blues";
        const string intake = @"C:\CadenzaUiTest\Intake";

        var dialog = OpenManageGenres(window, desktop);
        var bounds = dialog.BoundingRectangle;
        var resized = dialog.Patterns.Transform.Pattern;
        resized.Resize(bounds.Width - 30, bounds.Height - 24);
        WaitUntil(() => dialog.BoundingRectangle.Size != bounds.Size);
        var rememberedSize = dialog.BoundingRectangle.Size;
        WaitForAutomationId(dialog, "AddGenreButton").AsButton().Invoke();
        var name = WaitForAutomationId(dialog, "GenreNameInput").AsTextBox();
        WaitUntil(() => name.Properties.HasKeyboardFocus.Value);
        Keyboard.Type(genre);
        Keyboard.Press(VirtualKeyShort.RETURN);
        var review = WaitForAutomationId(dialog, "GenreChangeReview");
        WaitForText(review, $"Add '{genre}' as a Disc genre.");
        WaitForAutomationId(dialog, "ApplyGenreChangeButton").AsButton().Invoke();
        WaitForText(dialog, $"'{genre}' saved.");
        WaitForAutomationId(dialog, "ManageGenresSavedHeading").Name.Should().Be(genre);

        WaitForAutomationId(dialog, "ManageFoldersWithoutGenreTab").AsTabItem().Select();
        WaitForSourcePath(dialog, @"C:\CadenzaUiTest\CD-RIP\-incoming-");
        WaitForAutomationId(dialog, "AddGenreSourceButton").AsButton().Invoke();
        WaitForSourcePath(dialog, string.Empty).Text = intake;
        dialog.FindAllDescendants(condition => condition.ByAutomationId("GenreSourceTierPicker")).Last().AsComboBox().Select("NEW");
        WaitForAutomationId(dialog, "ReviewGenreChangeButton").AsButton().Invoke();
        WaitForText(dialog, $"Add NEW folder '{intake}'.");
        WaitForAutomationId(dialog, "ApplyGenreChangeButton").AsButton().Invoke();
        WaitForText(dialog, "Folders without a genre saved.");
        WaitForSourcePath(dialog, intake);

        WaitForAutomationId(dialog, "ManageGenreListTab").AsTabItem().Select();
        var genreList = WaitForAutomationId(dialog, "ManageGenresList").AsListBox();
        genreList.Patterns.Scroll.Pattern.SetScrollPercent(-1, 100);
        WaitUntil(() => genreList.Items.Any(item => item.Text == genre));
        genreList.Select(genre);
        WaitForAutomationId(dialog, "EditGenreButton").AsButton().Invoke();
        name = WaitForAutomationId(dialog, "GenreNameInput").AsTextBox();
        name.Text.Should().Be(genre);
        name.Click();
        name.Text = discarded;
        Keyboard.Press(VirtualKeyShort.ESCAPE);
        WaitUntil(() => !AutomationIdExists(desktop, "ManageGenresWindow"));
        var addedGenre = FindTreeItemByText(navigation, genre);
        addedGenre.Expand();
        WaitForText(addedGenre, "index");
        WaitForText(addedGenre, "folder tree");
        WaitForText(addedGenre, "performed by");
        navigation.FindFirstDescendant(condition => condition.ByName(discarded)).Should().BeNull();

        dialog = OpenManageGenres(window, desktop);
        dialog.BoundingRectangle.Size.Should().Be(rememberedSize);
        genreList = WaitForAutomationId(dialog, "ManageGenresList").AsListBox();
        genreList.Patterns.Scroll.Pattern.SetScrollPercent(-1, 100);
        WaitUntil(() => genreList.Items.Any(item => item.Text == genre));
        genreList.Items.Should().Contain(item => item.Text == genre);
        genreList.Items.Should().NotContain(item => item.Text == discarded);
        WaitForAutomationId(dialog, "ManageFoldersWithoutGenreTab").AsTabItem().Select();
        WaitForSourcePath(dialog, intake);
    }

    [Fact]
    public void Manage_genres_applies_global_names_and_dragged_order_while_retaining_a_folder_tree_selection()
    {
        using var app = LaunchApplication(unknownAcrossTiers: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();
        OpenGenreFolderTree(window, "Baroque");

        var manager = OpenManageGenres(window, desktop);
        WaitForAutomationId(manager, "ManageTiersTab").AsTabItem().Select();
        WaitForAutomationId(manager, "SecondaryTierNameInput").AsTextBox().Text = "SECONDARY";
        WaitForAutomationId(manager, "ReviewTierNamesButton").AsButton().Invoke();
        WaitForText(manager, "2nd SORT  →  SECONDARY");
        WaitForAutomationId(manager, "ApplyTierNamesButton").AsButton().Invoke();
        WaitForText(manager, "Tier names saved.");

        WaitForAutomationId(manager, "ManageGenreListTab").AsTabItem().Select();
        var list = WaitForAutomationId(manager, "ManageGenresList").AsListBox();
        DragGenreRowAbove(list, list.Items.Single(item => item.Name == "Christmas"), list.Items[0]);
        WaitUntil(() => list.Items[0].Name == "Christmas");

        WaitForAutomationId(manager, "AddGenreSpacerButton").AsButton().Invoke();
        WaitUntil(() => list.Items[1].Name == "Genre spacer");
        DragGenreRowAbove(list, list.Items[1], list.Items[0]);
        WaitUntil(() => list.Items[0].Name == "Genre spacer" && list.Items[1].Name == "Christmas");
        list.Items[0].Click();
        using (Keyboard.Pressing(VirtualKeyShort.ALT))
        {
            Wait.UntilInputIsProcessed();
            Keyboard.Type(VirtualKeyShort.DOWN);
            Wait.UntilInputIsProcessed();
        }
        WaitUntil(() => list.Items[0].Name == "Christmas" && list.Items[1].Name == "Genre spacer");
        WaitForAutomationId(manager, "ApplyGenreOrderButton").AsButton().Invoke();
        WaitForText(manager, "Genre order saved.");
        WaitForAutomationId(manager, "CloseManageGenresButton").AsButton().Invoke();
        WaitUntil(() => !AutomationIdExists(desktop, "ManageGenresWindow"));
        WaitUntil(() => FindByAutomationId(window, "SecondSortDataScopeButton").Name == "SECONDARY library data");

        var tree = FindByAutomationId(window, "NavigationTree");
        var displayedChristmas = FindTreeItemByText(tree, "Christmas");
        var displayedBaroque = FindTreeItemByText(tree, "Baroque");
        displayedChristmas.BoundingRectangle.Top.Should().BeLessThan(displayedBaroque.BoundingRectangle.Top);
        FindTreeItemByText(displayedBaroque, "folder tree").IsSelected.Should().BeTrue();
        FindByAutomationId(window, "FolderTreeTabs").IsOffscreen.Should().BeFalse();
        WaitForText(tree, "Genre spacer").IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Source_folder_import_updates_the_active_tier_and_preserves_the_arranged_genre_order()
    {
        var token = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("Cadenza-UiGenreConfiguration-");
        var path = Path.Combine(directory.FullName, "genres.csv");
        try
        {
            var before = GenreCatalogSnapshot.Default;
            var desired = before.WithTierLabels(before.TierLabels with { Secondary = "ARCHIVE" });
            var sources = AudioGenreStorageCatalog.CreateConfiguredRoots(new AudioStorageOptions
                {
                    CuratedBasePath = UiTestCuratedBasePath,
                    SecondaryBasePath = @"C:\CadenzaUiTest\LESS GOOD",
                    StagingBasePath = @"C:\CadenzaUiTest\CD-RIP"
                })
                .Where(root => root.Key != "HeavyMetalMusic")
                .Select(root =>
                {
                    AudioGenreStorageCatalog.TryGetByRootKey(root.Key, out var scope);
                    return new AudioStorageBinding(root with { GenreKey = new TrackGenre(scope!.GenreFilter) }, true);
                })
                .Append(new AudioStorageBinding(new AudioStorageRoot("test-source-new", "NEW", @"C:\CadenzaUiTest\CD-RIP\-incoming-",
                    AudioStorageRootRole.Staging, 2), true))
                .Append(new AudioStorageBinding(new AudioStorageRoot("portable", "ARCHIVE", @"D:\Archive\Baroque", AudioStorageRootRole.Secondary, 1)
                    { GenreKey = TrackGenre.Baroque }, true)).ToArray();
            await new GenreConfigurationCsv().WriteAsync(path, new GenreConfigurationInventory(desired, sources), token);

            using var app = LaunchApplication(unknownAcrossTiers: true);
            using var automation = new UIA3Automation();
            var window = GetMainWindow(app.Application, automation);
            var desktop = automation.GetDesktop();
            FindByAutomationId(window, "PrimeDataScopeButton").Click();
            OpenGenreFolderTree(window, "Heavy Metal");
            var manager = OpenManageGenres(window, desktop);
            var order = WaitForAutomationId(manager, "ManageGenresList").AsListBox();
            DragGenreRowAbove(order, order.Items.Single(item => item.Name == "Christmas"), order.Items[0]);
            WaitUntil(() => order.Items[0].Name == "Christmas");
            WaitForAutomationId(manager, "AddGenreSpacerButton").AsButton().Invoke();
            WaitUntil(() => order.Items[1].Name == "Genre spacer");
            WaitForAutomationId(manager, "ApplyGenreOrderButton").AsButton().Invoke();
            WaitForText(manager, "Genre order saved.");

            var match = OpenImportMapping();
            WaitForAutomationId(match, "ContinueGenreImportButton").IsEnabled.Should().BeFalse();
            WaitForAutomationId(match, "CancelGenreImportMappingButton").AsButton().Invoke();
            WaitUntil(() => !AutomationIdExists(desktop, "GenreImportTierMappingWindow"));
            AutomationIdExists(desktop, "GenreConfigurationReviewWindow").Should().BeFalse();

            var review = OpenImportReview();
            WaitForText(review, @"Deactivate PRIME folder 'C:\CadenzaUiTest\MUSIC\HEAVY METAL' (genre 'Heavy Metal'). Observation history is kept.");
            WaitForText(review, @"Add 2nd SORT folder 'D:\Archive\Baroque' (genre 'Baroque').");
            WaitForAutomationId(review, "CancelGenreConfigurationButton").AsButton().Invoke();
            WaitUntil(() => !AutomationIdExists(desktop, "GenreConfigurationReviewWindow"));
            WaitForText(FindByAutomationId(window, "NavigationTree"), "Heavy Metal");

            review = OpenImportReview();
            WaitForAutomationId(review, "ApplyGenreConfigurationButton").AsButton().Invoke();
            WaitForText(manager, "Source folders imported.");
            WaitForAutomationId(manager, "CloseManageGenresButton").AsButton().Invoke();
            WaitUntil(() => !AutomationIdExists(desktop, "ManageGenresWindow"));
            var tree = FindByAutomationId(window, "NavigationTree");
            WaitUntil(() => tree.FindFirstDescendant(condition => condition.ByName("Heavy Metal")) is null);
            FindTreeItemByText(FindTreeItemByText(tree, "Music"), "folder tree").IsSelected.Should().BeTrue();
            WaitUntil(() => FindTreeItemByText(tree, "Christmas").BoundingRectangle.Top
                < FindTreeItemByText(tree, "Baroque").BoundingRectangle.Top);
            var christmasTop = FindTreeItemByText(tree, "Christmas").BoundingRectangle.Top;
            var baroqueTop = FindTreeItemByText(tree, "Baroque").BoundingRectangle.Top;
            tree.FindAllDescendants(condition => condition.ByName("Genre spacer")).Should()
                .Contain(spacer => spacer.BoundingRectangle.Top > christmasTop && spacer.BoundingRectangle.Top < baroqueTop);
            FindByAutomationId(window, "SecondSortDataScopeButton").Name.Should().Be("2nd SORT library data");
            FindByAutomationId(window, "SecondSortDataScopeButton").Click();
            WaitForText(tree, "Heavy Metal");

            AutomationElement OpenImportReview()
            {
                var mapping = OpenImportMapping();
                WaitForText(mapping, "Existing tier for ARCHIVE").AsComboBox().Select("2nd SORT");
                WaitForAutomationId(mapping, "ContinueGenreImportButton").AsButton().Invoke();
                return WaitForAutomationId(desktop, "GenreConfigurationReviewWindow");
            }

            AutomationElement OpenImportMapping()
            {
                var open = WaitForAutomationId(manager, "ImportGenreConfigurationButton").AsButton();
                WaitUntil(() => open.IsEnabled);
                open.Invoke();
                var picker = WaitForText(desktop, "Import Source Folders");
                var name = WaitUntilNotNull(() => picker.FindAllDescendants(condition => condition.ByControlType(ControlType.Edit))
                    .Select(entry => (Entry: entry, Bounds: entry.Properties.BoundingRectangle.ValueOrDefault))
                    .Where(entry => entry.Bounds.Width > 0 && entry.Bounds.Height > 0)
                    .OrderByDescending(entry => entry.Bounds.Top)
                    .Select(entry => entry.Entry)
                    .FirstOrDefault()).AsTextBox();
                name.Text = path;
                name.Focus();
                Keyboard.Type(VirtualKeyShort.RETURN);
                return WaitForAutomationId(desktop, "GenreImportTierMappingWindow");
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Folder_tree_unknown_follows_the_selected_tier_and_hides_when_empty()
    {
        using var app = LaunchApplication(unknownAcrossTiers: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "NewDataScopeButton").Click();
        OpenGenreFolderTree(window, "Modern");

        var tabs = WaitForAutomationId(window, "FolderTreeTabs");
        WaitForText(tabs, "FILES");
        WaitForText(tabs, "Unknown").Click();
        WaitForAutomationId(window, "FolderTreeScopeText").Name
            .Should().Be("Audio without a matching catalog disc in NEW");
        WaitForText(WaitForAutomationId(window, "FolderTreeRowsGrid"), "01 New recording.flac");
        tabs.FindFirstDescendant(condition => condition.ByText("MISSING")).Should().BeNull();

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenGenreFolderTree(window, "Modern");
        WaitForText(WaitForAutomationId(window, "FolderTreeTabs"), "Unknown").Click();
        var grid = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(grid, "Loose Baroque.flac");
        grid.FindFirstDescendant(condition => condition.ByText("01 New recording.flac")).Should().BeNull();

        FindByAutomationId(window, "SecondSortDataScopeButton").Click();
        OpenGenreFolderTree(window, "Modern");
        tabs = WaitForAutomationId(window, "FolderTreeTabs");
        WaitForText(tabs, "FILES");
        tabs.FindFirstDescendant(condition => condition.ByText("Unknown")).Should().BeNull();

        FindByAutomationId(window, "AllDataScopeButton").Click();
        OpenGenreFolderTree(window, "Modern");
        WaitForText(WaitForAutomationId(window, "FolderTreeTabs"), "Unknown").Click();
        grid = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(grid, "Loose Baroque.flac");
        WaitForText(grid, "01 New recording.flac");
    }

    [Fact]
    public void Folder_tree_routes_missing_files_to_the_missing_tab()
    {
        using var app = LaunchApplication(missingFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var tabs = WaitForAutomationId(window, "FolderTreeTabs");
        var files = WaitForText(tabs, "FILES");
        var missing = WaitForText(tabs, "MISSING");
        files.Click();
        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(rows, "01 - Concerto for Orchestra.flac");
        rows.FindFirstDescendant(condition => condition.ByText("02 - Missing fixture.flac")).Should().BeNull();

        missing.Click();
        rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(rows, "02 - Missing fixture.flac");
        rows.FindFirstDescendant(condition => condition.ByText("01 - Concerto for Orchestra.flac")).Should().BeNull();
    }

    [Fact]
    public void Folder_tree_lists_last_known_files_in_missing_when_the_root_is_unavailable()
    {
        using var app = LaunchApplication(unavailableFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var tabs = WaitForAutomationId(window, "FolderTreeTabs");
        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(rows, "The configured audio storage root is unavailable.");
        rows.FindFirstDescendant(condition => condition.ByText("01 - Concerto for Orchestra.flac")).Should().BeNull();

        WaitForText(tabs, "MISSING").Click();
        rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(rows, "missing (root unavailable)");
        WaitForText(rows, "01 - Concerto for Orchestra.flac").Click();
        WaitUntil(() => FindByAutomationId(window, "FolderTreeRefreshSelectedButton").IsEnabled);
        FindByAutomationId(window, "FolderTreeForgetSelectedLocationsButton").IsEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Folder_tree_enter_or_double_click_opens_edit_music_for_the_selected_file(bool detached, bool useEnter)
    {
        using var app = LaunchApplication(stagedFolderTree: detached);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();

        FindByAutomationId(window, detached ? "NewDataScopeButton" : "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);

        AutomationElement paneWindow = window;
        if (detached)
        {
            WaitForText(WaitForAutomationId(window, "FolderTreeTabs"), "FILES").RightClick();
            WaitForText(desktop, "Detach Folder Tree tab").AsMenuItem().Invoke();
            paneWindow = WaitForAutomationId(desktop, "DetachedFolderTreeWindow");
        }

        var rows = WaitForAutomationId(paneWindow, "FolderTreeRowsGrid");
        var disc5 = WaitForText(rows, "5: Bela Bartok");
        var disc20 = WaitForText(rows, "20: Beethoven Symphonies");
        var disc21 = WaitForText(rows, "21: Beethoven Piano Sonatas");
        disc5.BoundingRectangle.Top.Should().BeLessThan(disc20.BoundingRectangle.Top);
        disc20.BoundingRectangle.Top.Should().BeLessThan(disc21.BoundingRectangle.Top);
        WaitForText(rows, "Bela Bartok #0005");
        const string fileName = "01 - Concerto for Orchestra.flac";
        var file = WaitForText(rows, fileName);
        if (useEnter)
        {
            file.Click();
            var search = WaitForAutomationId(paneWindow, "FolderTreeSearchBox");
            search.Click();
            WaitUntil(() => search.Properties.HasKeyboardFocus.Value);
            Keyboard.Press(VirtualKeyShort.RETURN);
            Keyboard.Release(VirtualKeyShort.RETURN);
            Wait.UntilInputIsProcessed();
            AutomationIdExists(desktop, "DiscTitleBox").Should().BeFalse();

            file.Click();
            Keyboard.Press(VirtualKeyShort.RETURN);
            Keyboard.Release(VirtualKeyShort.RETURN);
        }
        else
        {
            file.DoubleClick();
        }

        WaitForAutomationId(desktop, "DiscTitleBox").AsTextBox().Text.Should().Be("Bela Bartok");
        WaitForAutomationId(desktop, "TrackTitleBox").AsTextBox().Text.Should().Be("Concerto for Orchestra");
        WaitForWindowTitle(desktop, "Edit Music");
        ElementTextIsSelected(rows, fileName).Should().BeTrue();
        CloseEditor(automation);

        WaitForAutomationId(paneWindow, "FolderTreePlayInMusicPlayerButton").AsButton().Invoke();
        WaitForText(paneWindow, "UI test handed the physical file to the Windows default music player");
    }

    [Fact]
    public void Folder_tree_clear_search_returns_focus_and_typed_disc_id_jump_selects_the_disc()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);

        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        var searchBox = FindByAutomationId(window, "FolderTreeSearchBox").AsTextBox();
        searchBox.Focus();
        Keyboard.Type("moonlight");
        WaitForText(rows, "01 - Moonlight Sonata.flac");
        WaitUntil(() => rows.FindAllDescendants(
            condition => condition.ByText("01 - Concerto for Orchestra.flac")).Length == 0);

        FindByAutomationId(window, "FolderTreeClearSearchButton").AsButton().Invoke();
        WaitUntil(() => searchBox.Text.Length == 0);
        WaitForText(rows, "01 - Concerto for Orchestra.flac");

        Keyboard.Type("21");
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac"));
    }

    [Fact]
    public void List_files_keeps_group_context_visible_and_folder_tree_supports_vertical_navigation()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Pressing(VirtualKeyShort.CONTROL);
        Keyboard.Press(VirtualKeyShort.KEY_L);
        Keyboard.Release(VirtualKeyShort.CONTROL);

        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        var discHeader = WaitForText(rows, "5: Bela Bartok");
        var folderHeader = WaitForText(rows, Path.Combine("MUSIC", "Bela Bartok #0005"));
        var firstFile = WaitForText(rows, "01 - Concerto for Orchestra.flac");
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Concerto for Orchestra.flac"));

        discHeader.BoundingRectangle.Top.Should().BeLessThan(folderHeader.BoundingRectangle.Top);
        folderHeader.BoundingRectangle.Top.Should().BeLessThan(firstFile.BoundingRectangle.Top);
        discHeader.BoundingRectangle.Top.Should().BeGreaterThanOrEqualTo(rows.BoundingRectangle.Top);

        Keyboard.Press(VirtualKeyShort.DOWN);
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Symphony No. 5.flac"));

        Keyboard.Press(VirtualKeyShort.UP);
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Concerto for Orchestra.flac"));

        Keyboard.Press(VirtualKeyShort.END);
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac"));

        Keyboard.Press(VirtualKeyShort.HOME);
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Concerto for Orchestra.flac"));

        Keyboard.Press(VirtualKeyShort.NEXT);
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac"));

        Keyboard.Press(VirtualKeyShort.PRIOR);
        WaitUntil(() => !ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac"));
    }

    [Fact]
    public void List_files_realizes_a_distant_group_and_keeps_its_context_visible()
    {
        using var app = LaunchApplication(deepFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Moonlight Sonata").Click();
        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Pressing(VirtualKeyShort.CONTROL);
        Keyboard.Press(VirtualKeyShort.KEY_L);
        Keyboard.Release(VirtualKeyShort.CONTROL);

        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        var columnHeader = WaitForText(rows, "CD track");
        var discHeader = WaitForText(rows, "21: Beethoven Piano Sonatas");
        var folderHeader = WaitForText(rows, Path.Combine("MUSIC", "Beethoven Piano Sonatas #0021"));
        var selectedFile = WaitForText(rows, "01 - Moonlight Sonata.flac");
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac"));
        WaitUntil(() => FindByAutomationId(window, "StatusMessage").Name
            == "Showing files for Disc ID 0021");

        columnHeader = WaitForText(rows, "CD track");
        discHeader = WaitForText(rows, "21: Beethoven Piano Sonatas");
        folderHeader = WaitForText(rows, Path.Combine("MUSIC", "Beethoven Piano Sonatas #0021"));
        selectedFile = WaitForText(rows, "01 - Moonlight Sonata.flac");
        discHeader.BoundingRectangle.Top.Should().BeLessThan(folderHeader.BoundingRectangle.Top);
        folderHeader.BoundingRectangle.Top.Should().BeLessThan(selectedFile.BoundingRectangle.Top);
        discHeader.BoundingRectangle.Top.Should().BeInRange(
            columnHeader.BoundingRectangle.Bottom,
            columnHeader.BoundingRectangle.Bottom + 24);
        selectedFile.BoundingRectangle.Bottom.Should().BeLessThanOrEqualTo(rows.BoundingRectangle.Bottom);
    }

    [Fact]
    public void Folder_tree_home_and_end_reach_visible_boundaries_in_a_deep_virtualized_view()
    {
        using var app = LaunchApplication(deepFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(rows, "01 - Deep filler track 1-1.flac").Click();
        rows.Focus();

        var initialPositionStatus = rows.Properties.ItemStatus.ValueOrDefault;
        Keyboard.Press(VirtualKeyShort.END);

        WaitUntil(() => ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac"));
        WaitUntil(() => rows.Properties.ItemStatus.ValueOrDefault?.StartsWith(
                "Rows positioned",
                StringComparison.Ordinal) == true
            && rows.Properties.ItemStatus.ValueOrDefault != initialPositionStatus);
        var finalRow = WaitForText(rows, "01 - Moonlight Sonata.flac");
        ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac").Should().BeTrue(
            "the final selection must survive delayed DataGrid bring-into-view work");
        finalRow.BoundingRectangle.Top.Should().BeGreaterThanOrEqualTo(rows.BoundingRectangle.Top);
        finalRow.BoundingRectangle.Bottom.Should().BeLessThanOrEqualTo(rows.BoundingRectangle.Bottom);
        finalRow.BoundingRectangle.Bottom.Should().BeGreaterThanOrEqualTo(
            rows.BoundingRectangle.Bottom - 48,
            "End should place the final physical row at the bottom, not above a trailing blank viewport");

        Keyboard.Press(VirtualKeyShort.HOME);

        WaitUntil(() => ElementTextIsSelected(rows, "01 - Deep filler track 1-1.flac"));
        var firstRow = WaitForText(rows, "01 - Deep filler track 1-1.flac");
        firstRow.BoundingRectangle.Top.Should().BeGreaterThanOrEqualTo(rows.BoundingRectangle.Top);
        firstRow.BoundingRectangle.Bottom.Should().BeLessThanOrEqualTo(rows.BoundingRectangle.Bottom);
    }

    [Fact]
    public void Shared_navigation_uses_the_topmost_filtered_row_when_selection_is_not_displayed()
    {
        using var app = LaunchApplication(deepFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var navigation = FindByAutomationId(window, "NavigationTree");

        WaitForGridText(window, "Concerto for Orchestra").Click();
        var catalogSearch = FindByAutomationId(window, "SearchBox").AsTextBox();
        catalogSearch.Text = "Beethoven";
        WaitForGridText(window, "Symphony No. 5");
        WaitForGridText(window, "Moonlight Sonata");
        FindByAutomationId(window, "ClearSearchButton").Focus();
        Wait.UntilInputIsProcessed();
        Keyboard.Press(VirtualKeyShort.UP);
        WaitUntil(() => GridTextIsSelected(window, "Symphony No. 5"));

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        rows.Focus();
        Keyboard.Press(VirtualKeyShort.END);
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac"));
        var folderTreeSearch = FindByAutomationId(window, "FolderTreeSearchBox").AsTextBox();
        folderTreeSearch.Text = "Deep filler";
        FindByAutomationId(window, "FolderTreeClearSearchButton").Focus();
        Wait.UntilInputIsProcessed();
        Keyboard.Press(VirtualKeyShort.UP);
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Deep filler track 1-1.flac"));
    }

    [Fact]
    public void List_files_keeps_the_second_sort_target_at_the_top_after_late_view_restore()
    {
        using var app = LaunchApplication(deepFolderTree: true, nonDefaultFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "SecondSortDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        rows.Focus();
        Keyboard.Press(VirtualKeyShort.END);
        Keyboard.Press(VirtualKeyShort.PRIOR);

        var navigation = FindByAutomationId(window, "NavigationTree");
        WaitForText(FindTreeItemByText(navigation, "Neoclassical"), "composer").Click();
        WaitForGridText(window, "Symphony No. 5").Click();
        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Pressing(VirtualKeyShort.CONTROL);
        Keyboard.Press(VirtualKeyShort.KEY_L);
        Keyboard.Release(VirtualKeyShort.CONTROL);

        rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        var columnHeader = WaitForText(rows, "CD track");
        var discHeader = WaitForText(rows, "20: Beethoven Symphonies");
        var folderHeader = WaitForText(rows, "Beethoven Symphonies #0020");
        var selectedFile = WaitForText(rows, "01 - Symphony No. 5.flac");
        WaitUntil(() => FindByAutomationId(window, "StatusMessage").Name
            != "Opening files for Disc ID 0020…");
        FindByAutomationId(window, "StatusMessage").Name
            .Should().Be("Showing files for Disc ID 0020");
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Symphony No. 5.flac"));

        WaitUntil(() => rows.Properties.ItemStatus.ValueOrDefault?.StartsWith(
            "Rows positioned",
            StringComparison.Ordinal) == true);
        columnHeader = WaitForText(rows, "CD track");
        discHeader = WaitForText(rows, "20: Beethoven Symphonies");
        folderHeader = WaitForText(rows, "Beethoven Symphonies #0020");
        selectedFile = WaitForText(rows, "01 - Symphony No. 5.flac");
        discHeader.BoundingRectangle.Top.Should().BeInRange(
            columnHeader.BoundingRectangle.Bottom,
            columnHeader.BoundingRectangle.Bottom + 24);
        discHeader.BoundingRectangle.Top.Should().BeLessThan(folderHeader.BoundingRectangle.Top);
        folderHeader.BoundingRectangle.Top.Should().BeLessThan(selectedFile.BoundingRectangle.Top);
        ElementTextIsSelected(rows, "01 - Symphony No. 5.flac").Should().BeTrue();
    }

    [Fact]
    public void Folder_tree_end_from_direct_second_sort_view_selects_the_last_file()
    {
        using var app = LaunchApplication(nonDefaultFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "SecondSortDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        rows.Focus();
        Keyboard.Press(VirtualKeyShort.END);

        WaitUntil(() => ElementTextIsSelected(rows, "01 - Symphony No. 5.flac"));
    }

    [Fact]
    public void Folder_tree_navigation_keys_work_when_folder_tree_is_the_startup_view()
    {
        using var app = LaunchApplication(startInFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(rows, "01 - Moonlight Sonata.flac");

        Keyboard.Press(VirtualKeyShort.END);

        WaitUntil(() => ElementTextIsSelected(rows, "01 - Moonlight Sonata.flac"));
        Keyboard.Press(VirtualKeyShort.HOME);
        WaitUntil(() => ElementTextIsSelected(rows, "01 - Concerto for Orchestra.flac"));
    }

    [Fact]
    public void Folder_tree_startup_loading_does_not_block_switching_to_a_catalog_view()
    {
        using var app = LaunchApplication(
            startInFolderTree: true,
            slowFolderTreePreparation: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForAutomationId(window, "FolderTreePreparationStatus");
        var stopwatch = Stopwatch.StartNew();
        FindByAutomationId(window, "Music").Click();
        WaitUntil(() => FindByAutomationId(window, "SearchCaption").Name
            == "Search in View 'Music\\index'");
        stopwatch.Stop();

        stopwatch.Elapsed.Should().BeLessThan(
            TimeSpan.FromSeconds(5),
            "background Folder Tree preparation must not delay navigation");
    }

    [Fact]
    public void Folder_tree_reveals_exactly_one_selected_physical_file_through_the_explicit_command()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        var reveal = FindByAutomationId(window, "FolderTreeRevealInFileManagerButton").AsButton();

        reveal.IsEnabled.Should().BeFalse();
        WaitForText(rows, "01 - Concerto for Orchestra.flac").Click();
        WaitUntil(() => reveal.IsEnabled);
        reveal.Invoke();

        WaitForText(window, "UI test opened the physical file's folder in the file manager");
        WaitForText(rows, "01 - Concerto for Orchestra.flac");
    }

    [Fact]
    public void Windows_default_music_player_is_available_for_one_explicit_physical_file_without_configuration()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var play = FindByAutomationId(window, "FolderTreePlayInMusicPlayerButton").AsButton();
        play.IsEnabled.Should().BeFalse();
        WaitForText(WaitForAutomationId(window, "FolderTreeRowsGrid"), "01 - Concerto for Orchestra.flac").Click();

        WaitUntil(() => play.IsEnabled);
        play.Invoke();
        WaitForText(window, "UI test handed the physical file to the Windows default music player");
    }

    [Fact]
    public void Managed_notes_require_complete_preview_before_the_fake_atomic_write()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        WaitForText(WaitForAutomationId(window, "FolderTreeRowsGrid"), "01 - Concerto for Orchestra.flac").Click();
        var previewButton = FindByAutomationId(window, "FolderTreePreviewManagedNotesButton").AsButton();
        WaitUntil(() => previewButton.IsEnabled);
        previewButton.Invoke();

        var preview = WaitForAutomationId(desktop, "ManagedNotesPreviewWindow");
        WaitForText(preview, "1 ready, 0 blocked; no files changed");
        var content = WaitForAutomationId(preview, "ManagedNotesPreviewContent").AsTextBox().Text;
        content.Should().Contain(ManagedNotesContract.Marker);
        content.Should().Contain("They are not mappings to individual physical audio files.");
        var write = FindByAutomationId(preview, "PerformManagedNotesWriteButton").AsButton();
        write.IsEnabled.Should().BeTrue();
        write.Invoke();
        WaitForText(preview, "Notes write complete: 1 written, 0 failed, 0 not started");
        FindByAutomationId(preview, "CloseManagedNotesPreviewButton").AsButton().Invoke();
    }

    [Fact]
    public void Folder_conversion_executes_from_the_review_preview_without_a_second_confirmation()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "PrimeDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var rows = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(rows, "01 - Concerto for Orchestra.flac").Click();
        var convert = FindByAutomationId(window, "FolderTreeConvertToLeadingButton").AsButton();
        WaitUntil(() => convert.IsEnabled);
        convert.Invoke();

        var desktop = automation.GetDesktop();
        WaitUntil(() =>
            AutomationIdExists(desktop, "FolderTransformationPreviewWindow")
            || FindByAutomationId(window, "FolderTreeStatusText").Name.StartsWith(
                "Could not prepare transformation preview:",
                StringComparison.Ordinal));
        FindByAutomationId(window, "FolderTreeStatusText").Name
            .Should().NotStartWith("Could not prepare transformation preview:");
        var preview = WaitForAutomationId(desktop, "FolderTransformationPreviewWindow");
        WaitForText(preview, "1 ready, 0 blocked");
        WaitForText(preview, "Affected physical files — all folders (1)");
        WaitForText(preview, "All affected files are shown. Select a folder above to inspect its planning checks and execution details.");
        var previewEntries = FindByAutomationId(preview, "FolderTransformationPreviewEntriesGrid");
        WaitForText(previewEntries, $@"{UiTestCuratedBasePath}\NEOCLASSICAL\Bela Bartok #0005").Click();
        WaitForText(preview, "Affected physical files — Disc ID 0005 (1)");
        WaitForText(preview, "Ready to rename");
        WaitForText(preview, "All planning checks passed.");
        WaitForText(preview, "Not yet performed");
        WaitForText(previewEntries, $@"{UiTestCuratedBasePath}\NEOCLASSICAL\Bela Bartok #0005").Click();
        WaitForText(preview, "Affected physical files — all folders (1)");
        WaitForText(preview, "All affected files are shown. Select a folder above to inspect its planning checks and execution details.");
        WaitForText(preview, $@"{UiTestCuratedBasePath}\NEOCLASSICAL\0005 Bela Bartok");
        var perform = FindByAutomationId(preview, "PerformFolderTransformationButton").AsButton();
        perform.IsEnabled.Should().BeTrue();
        FindByAutomationId(preview, "PreviewReverseFolderTransformationButton").AsButton()
            .IsEnabled.Should().BeFalse();
        perform.Invoke();
        WaitForText(preview, "UI test operation completed: 1 folders");
        FindByAutomationId(preview, "PreviewReverseFolderTransformationButton").AsButton()
            .IsEnabled.Should().BeTrue();
        FindByAutomationId(preview, "CloseFolderTransformationPreviewButton").AsButton().Invoke();

        WaitUntil(() => !AutomationIdExists(desktop, "FolderTransformationPreviewWindow"));
        WaitForText(rows, "Bela Bartok #0005");
        WaitForText(rows, "01 - Concerto for Orchestra.flac");
    }

    [Fact]
    public void Editor_shows_disc_paths_from_the_shared_snapshot_without_a_physical_track_mapping()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        OpenEditorAndAssertDiscTitle(window, automation, "Bela Bartok");

        var desktop = automation.GetDesktop();
        var editor = WaitForWindowTitle(desktop, "Edit Music");
        var heading = WaitForAutomationId(editor, "DiscFilepathsHeading");
        heading.Name.Should().Be("Disc filepaths");
        var pathBox = WaitForAutomationId(editor, "DiscFileLocationPathBox").AsTextBox();
        pathBox.Text
            .Should().Be($@"{UiTestCuratedBasePath}\NEOCLASSICAL\Bela Bartok #0005");
        pathBox.BoundingRectangle.Left.Should().Be(heading.BoundingRectangle.Left);
        AutomationIdExists(desktop, "TrackFileSubpathBox").Should().BeFalse();
        FindByAutomationId(desktop, "RefreshFilepathsButton").AsButton().IsEnabled.Should().BeTrue();
        var reveal = FindByAutomationId(desktop, "RevealDiscLocationInFileManagerButton").AsButton();
        (reveal.BoundingRectangle.Left - pathBox.BoundingRectangle.Right).Should().BeInRange(0, 18);
        reveal.IsEnabled.Should().BeTrue();
        reveal.Invoke();
        WaitForText(desktop, "UI test opened the disc folder in the file manager");
    }

    [Fact]
    public void Blu_ray_uses_the_same_lossless_and_lossy_audio_format_fields_as_file_media()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();

        FindByAutomationId(window, "StartNewDiscButton").AsButton().Invoke();
        WaitForWindowTitle(desktop, "New disc");
        FindByAutomationId(desktop, "MediaBox").AsComboBox().Select("blu-ray");

        var formatBox = WaitForAutomationId(desktop, "FileFormatBox").AsComboBox();
        WaitUntil(() => string.IsNullOrEmpty(formatBox.SelectedItem?.Text));
        AutomationIdExists(desktop, "FileSampleRateBox").Should().BeFalse();
        AutomationIdExists(desktop, "FileBitDepthBox").Should().BeFalse();
        AutomationIdExists(desktop, "FileCodecBox").Should().BeFalse();
        AutomationIdExists(desktop, "FileBitRateBox").Should().BeFalse();

        formatBox.Select("Lossless");

        WaitUntil(() => formatBox.SelectedItem?.Text == "Lossless");
        var losslessSampleRate = WaitForAutomationId(desktop, "FileSampleRateBox");
        var bitDepth = WaitForAutomationId(desktop, "FileBitDepthBox");
        formatBox.BoundingRectangle.Left.Should().BeLessThan(bitDepth.BoundingRectangle.Left);
        bitDepth.BoundingRectangle.Top.Should().BeLessThan(losslessSampleRate.BoundingRectangle.Top);
        AutomationIdExists(desktop, "FileCodecBox").Should().BeFalse();
        AutomationIdExists(desktop, "FileBitRateBox").Should().BeFalse();

        formatBox.Select("Lossy");

        WaitUntil(() => formatBox.SelectedItem?.Text == "Lossy");
        WaitUntil(() => AutomationIdExists(desktop, "FileCodecBox"));
        var codec = FindByAutomationId(desktop, "FileCodecBox");
        var bitRate = WaitForAutomationId(desktop, "FileBitRateBox");
        var lossySampleRate = WaitForAutomationId(desktop, "FileSampleRateBox");
        formatBox.BoundingRectangle.Left.Should().BeLessThan(bitRate.BoundingRectangle.Left);
        codec.BoundingRectangle.Left.Should().BeLessThan(bitRate.BoundingRectangle.Left);
        bitRate.BoundingRectangle.Top.Should().BeLessThan(lossySampleRate.BoundingRectangle.Top);
        AutomationIdExists(desktop, "FileBitDepthBox").Should().BeFalse();

        formatBox.Items[0].Select();

        WaitUntil(() => !AutomationIdExists(desktop, "FileSampleRateBox"));
        AutomationIdExists(desktop, "FileCodecBox").Should().BeFalse();
        AutomationIdExists(desktop, "FileBitRateBox").Should().BeFalse();

        FindByAutomationId(desktop, "EditorCancelButton").AsButton().Invoke();
        ClickUnsavedChangesPromptButton(automation, "No");
        app.Application.HasExited.Should().BeFalse();
    }

    [Fact]
    public void Folder_tree_tab_explicitly_detaches_to_peer_window_and_reattaches_once()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "NewDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var tabs = WaitForAutomationId(window, "FolderTreeTabs");
        var desktop = automation.GetDesktop();
        var filesTab = WaitForText(tabs, "FILES");
        filesTab.Click();
        filesTab.RightClick();
        var detach = WaitForText(desktop, "Detach Folder Tree tab").AsMenuItem();
        detach.IsEnabled.Should().BeTrue();
        detach.Invoke();

        var detached = WaitUntilNotNull(() => desktop.FindFirstDescendant(
            condition => condition.ByAutomationId("DetachedFolderTreeWindow")));
        var topLevelWindows = desktop
            .FindAllChildren(condition => condition.ByControlType(ControlType.Window))
            .Select(element =>
                $"'{element.Properties.Name.ValueOrDefault}' "
                + $"[{element.Properties.AutomationId.ValueOrDefault}]")
            .ToArray();
        detached.Should().NotBeNull(
            "the detach command should create its peer window. FILES tab still docked: {0}. Top-level windows: {1}",
            tabs.FindAllDescendants().Any(element => element.Name == "FILES"),
            string.Join(", ", topLevelWindows));
        WaitForAutomationId(detached!, "FolderTreeRowsGrid");
        FindByAutomationId(detached!, "ReattachFolderTreeTabButton").AsButton().Invoke();

        WaitUntil(() => !AutomationIdExists(desktop, "DetachedFolderTreeWindow"));
        WaitForText(WaitForAutomationId(window, "FolderTreeTabs"), "FILES");
        desktop.FindAllDescendants(condition => condition.ByAutomationId("DetachedFolderTreeWindow"))
            .Should().BeEmpty();
    }

    [Fact]
    public void App_launches_in_ui_test_mode_and_shows_default_view_rows()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "NavigationTree").Should().NotBeNull();
        FindByAutomationId(window, "LibraryRowsGrid").Should().NotBeNull();
        WaitForText(window, "Concerto for Orchestra");
        WaitForText(window, "Symphony No. 5");
    }

    [Fact]
    public void Editor_window_is_closed_when_application_starts()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra");

        window.FindFirstDescendant(condition => condition.ByAutomationId("DiscTitleBox")).Should().BeNull();
        automation.GetDesktop()
            .FindFirstDescendant(condition => condition.ByAutomationId("DiscTitleBox"))
            .Should().BeNull();
    }

    [Fact]
    public void Default_double_click_action_plays_that_disc_without_opening_the_editor()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        var row = WaitForGridText(window, "Concerto for Orchestra");
        row.Click();
        WaitUntil(() => FindByAutomationId(window, "PlayDiscButton").AsButton().IsEnabled);
        row.DoubleClick();

        WaitForCatalogPlaybackHandoff(window);
        AutomationIdExists(automation.GetDesktop(), "DiscTitleBox").Should().BeFalse(
            "Play disc is the compatibility default for existing settings");
    }

    [Fact]
    public void Configured_double_click_action_opens_the_clicked_disc_in_the_editor()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();

        FindByAutomationId(window, "SettingsButton").AsButton().Invoke();
        WaitForAutomationId(desktop, "DoubleClickActionMenuItem").AsMenuItem().Click();
        WaitForAutomationId(desktop, "DoubleClickOpenInEditorMenuItem").AsMenuItem().Invoke();

        WaitForGridText(window, "Symphony No. 5").DoubleClick();

        WaitForAutomationId(desktop, "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Beethoven Symphonies");
    }

    [Fact]
    public void Alternate_native_media_key_handling_plays_the_selected_catalog_disc()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();

        FindByAutomationId(window, "SettingsButton").AsButton().Invoke();
        WaitForAutomationId(desktop, "AlternateMediaKeyHandlingMenuItem").AsMenuItem().Invoke();
        WaitForGridText(window, "Concerto for Orchestra").Click();
        FindByAutomationId(window, "LibraryRowsGrid").Focus();

        var messageResult = SendMessage(
            new IntPtr(window.Properties.NativeWindowHandle.Value),
            MediaKeyInputRouting.AppCommandWindowMessage,
            IntPtr.Zero,
            new IntPtr((long)MediaKeyInputRouting.MediaPlayPauseAppCommand << 16));

        messageResult.Should().Be(new IntPtr(1),
            "a handled WM_APPCOMMAND must return TRUE so Windows does not forward it to other media applications");
        WaitForCatalogPlaybackHandoff(window);
    }

    [Fact]
    public void Enter_on_selected_view_pane_row_opens_detached_editor_window_for_that_row()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Symphony No. 5").Click();
        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.RETURN);

        var editorWindow = WaitForWindowTitle(automation.GetDesktop(), "Edit Music");
        editorWindow.Name.Should().NotBe(window.Name);
        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Beethoven Symphonies");
    }

    [Fact]
    public void Main_window_remains_browsable_while_detached_editor_window_is_open()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        OpenEditorAndAssertDiscTitle(window, automation, "Bela Bartok");
        var titleBox = FindByAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox();
        titleBox.Text.Should().Be("Bela Bartok");

        FindByAutomationId(window, "SearchBox").AsTextBox().Text = "beethoven";

        WaitForGridText(window, "Symphony No. 5");
        titleBox.Text.Should().Be("Bela Bartok");
    }

    [Fact]
    public void Minimizing_main_window_keeps_detached_editor_available()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        FindByAutomationId(window, "StartNewDiscButton").AsButton().Invoke();
        var desktop = automation.GetDesktop();
        WaitForWindowTitle(desktop, "New disc");

        window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Minimized);

        WaitForAutomationId(desktop, "DiscTitleBox");
        FindByAutomationId(desktop, "EditorCancelButton").AsButton().Invoke();
        WaitUntil(() => !AutomationIdExists(desktop, "DiscTitleBox"));

        window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Normal);
        WaitUntil(() => FindByAutomationId(window, "StartNewDiscButton").AsButton().IsEnabled);
    }

    [Fact]
    public void Closing_editor_window_with_title_bar_close_prompts_and_discard_closes_without_validation_error()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        OpenEditorAndAssertDiscTitle(window, automation, "Bela Bartok");
        var editorWindow = WaitForWindowTitle(automation.GetDesktop(), "Edit Music").AsWindow();
        ReplaceTrackTitleWithKeyboard(automation, "Unsaved title");

        editorWindow.Close();

        ClickUnsavedChangesPromptButton(automation, "No");
        WaitUntil(() => !AutomationIdExists(automation.GetDesktop(), "DiscTitleBox"));
    }

    [Fact]
    public void Closing_application_with_editor_open_prompts_and_discard_exits_without_validation_error()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        OpenEditorAndAssertDiscTitle(window, automation, "Bela Bartok");
        ReplaceTrackTitleWithKeyboard(automation, "Unsaved title");

        window.AsWindow().Close();

        ClickUnsavedChangesPromptButton(automation, "No");
        WaitUntil(() => app.Application.HasExited);
    }

    [Fact]
    public void Search_box_filters_and_clears_result_rows()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        var clearSearchButton = FindByAutomationId(window, "ClearSearchButton").AsButton();

        WaitForGridText(window, "Concerto for Orchestra");
        clearSearchButton.Name.Should().Be("Clear");

        searchBox.Text = "beethoven";

        WaitForGridText(window, "Symphony No. 5");
        WaitForGridText(window, "Moonlight Sonata");
        WaitUntil(() => !GridContainsText(window, "Concerto for Orchestra"));

        clearSearchButton.Invoke();

        WaitForGridText(window, "Concerto for Orchestra");
        WaitForGridText(window, "Symphony No. 5");
        searchBox.Text.Should().BeEmpty();
    }

    [Fact]
    public void Edit_selection_button_opens_editor_for_selected_row()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();

        window.FindFirstDescendant(condition => condition.ByAutomationId("EditorTabs")).Should().BeNull();
        var desktop = automation.GetDesktop();
        var titleBox = WaitForAutomationId(desktop, "DiscTitleBox").AsTextBox();
        titleBox.Text.Should().Be("Bela Bartok");
        FindByAutomationId(desktop, "TrackTitleBox").Should().NotBeNull();

        FindByAutomationId(window, "SearchBox").AsTextBox().Text = "beethoven";

        WaitForGridText(window, "Symphony No. 5");
        titleBox.Text.Should().Be("Bela Bartok");
    }

    [Fact]
    public void Toolbar_shows_editor_actions_and_selection_edit_button()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForText(window, "New disc").Should().NotBeNull();
        WaitForText(window, "New track").Should().NotBeNull();
        FindByAutomationId(window, "PlayDiscButton").AsButton().Name.Should().Be("Play disc");
        FindByAutomationId(window, "ListDiscFilesButton").AsButton().Name.Should().Be("List files");
        FindByAutomationId(window, "OpenDiscFolderButton").AsButton().Name.Should().Be("Open folder");
        FindByAutomationId(window, "EditSelectionButton").AsButton().Name.Should().Be("Editor");
        FindByAutomationId(window, "EditSelectionMenu").AsButton().Name.Should().Be("Edit selection...");
    }

    [Fact]
    public void Edit_selection_menu_opens_full_editor_for_single_selected_track()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        FindByAutomationId(window, "EditSelectionMenu").AsButton().Invoke();

        var desktop = automation.GetDesktop();
        WaitForWindowTitle(desktop, "Edit Music");
        FindByAutomationId(desktop, "TrackTitleBox").Should().NotBeNull();
        FindByAutomationId(desktop, "TrackGenreBox").Should().NotBeNull();
    }

    [Fact]
    public void Go_to_disc_from_editor_shows_and_selects_target_track_in_music_index()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();

        WaitForText(window, "performed by").Click();
        WaitForGridText(window, "Symphony No. 5").Click();
        OpenEditorAndAssertDiscTitle(window, automation, "Beethoven Symphonies");

        FindByAutomationId(desktop, "EditorGoToDiscButton").AsButton().Invoke();

        WaitUntil(() => !AutomationIdExists(desktop, "DiscTitleBox"));
        WaitForGridText(window, "Symphony No. 5");
        WaitUntil(() => GridTextIsSelected(window, "Symphony No. 5"));
    }

    [Fact]
    public void Close_after_new_track_keeps_origin_row_selected_for_single_track_editing()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Symphony No. 5").Click();
        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.RETURN);

        var desktop = automation.GetDesktop();
        WaitForWindowTitle(desktop, "Edit Music");
        Keyboard.Pressing(VirtualKeyShort.CONTROL);
        Keyboard.Press(VirtualKeyShort.KEY_N);
        Keyboard.Release(VirtualKeyShort.CONTROL);
        WaitForWindowTitle(desktop, "New Music");
        GridTextIsSelected(window, "Symphony No. 5").Should().BeFalse();
        FindByAutomationId(desktop, "EditorCancelButton").AsButton().Invoke();
        WaitUntil(() => !AutomationIdExists(desktop, "DiscTitleBox"));

        WaitUntil(() => GridTextIsSelected(window, "Symphony No. 5"));
        WaitUntil(() => FindByAutomationId(window, "EditSelectionMenu").AsButton().IsEnabled);
        FindByAutomationId(window, "EditSelectionMenu").AsButton().Invoke();

        WaitForWindowTitle(desktop, "Edit Music");
        FindByAutomationId(desktop, "TrackTitleBox").Should().NotBeNull();
        FindByAutomationId(desktop, "TrackGenreBox").Should().NotBeNull();
    }

    [Fact]
    public void Saving_a_followed_disc_selects_its_exact_saved_row()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();

        WaitForGridText(window, "Concerto for Orchestra").Click();
        OpenEditorAndAssertDiscTitle(window, automation, "Bela Bartok");
        ReplaceTrackTitleWithKeyboard(automation, "Concerto for Orchestra revised");
        FindByAutomationId(desktop, "EditorDoneButton").AsButton().Invoke();

        WaitUntil(() => !AutomationIdExists(desktop, "DiscTitleBox"));
        WaitUntil(() => GridTextIsSelected(window, "Concerto for Orchestra"));
        app.Application.HasExited.Should().BeFalse();
    }

    [Fact]
    public void Saving_after_user_navigation_completely_hides_the_edited_disc_does_not_pull_the_view_back()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var desktop = automation.GetDesktop();

        WaitForGridText(window, "Concerto for Orchestra").Click();
        OpenEditorAndAssertDiscTitle(window, automation, "Bela Bartok");
        ReplaceTrackTitleWithKeyboard(automation, "Concerto for Orchestra revised");

        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        searchBox.Text = "beethoven";
        WaitForGridText(window, "Symphony No. 5");
        WaitUntil(() => !GridContainsText(window, "Concerto for Orchestra"));

        FindByAutomationId(desktop, "EditorDoneButton").AsButton().Invoke();

        WaitUntil(() => !AutomationIdExists(desktop, "DiscTitleBox"));
        searchBox.Text.Should().Be("beethoven");
        GridContainsText(window, "Concerto for Orchestra").Should().BeFalse();
        GridContainsText(window, "Symphony No. 5").Should().BeTrue();
        app.Application.HasExited.Should().BeFalse();
    }

    [Fact]
    public void Navigation_keys_from_navigation_tree_update_view_pane_row_selection()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        WaitUntil(() => GridTextIsSelected(window, "Concerto for Orchestra"));
        var musicNavigationItem = FindByAutomationId(window, "Music");
        musicNavigationItem.Focus();
        WaitUntil(() => musicNavigationItem.Properties.HasKeyboardFocus.Value);
        Keyboard.Press(VirtualKeyShort.DOWN);
        WaitUntil(() =>
            GridTextIsSelected(window, "Symphony No. 5")
            || GridTextIsSelected(window, "Moonlight Sonata"));
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();

        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().BeOneOf("Beethoven Symphonies", "Beethoven Piano Sonatas");
    }

    [Fact]
    public void Home_and_end_keys_select_first_and_last_view_pane_rows()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.END);
        WaitUntil(() => FindByAutomationId(window, "EditSelectionButton").AsButton().IsEnabled);
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();
        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Beethoven Piano Sonatas");
        FindByAutomationId(automation.GetDesktop(), "EditorCancelButton").AsButton().Invoke();
        WaitUntil(() => !AutomationIdExists(automation.GetDesktop(), "DiscTitleBox"));

        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.HOME);
        WaitUntil(() => FindByAutomationId(window, "EditSelectionButton").AsButton().IsEnabled);
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();
        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Bela Bartok");
    }

    [Fact]
    public void Vertical_navigation_keys_move_row_selection_and_keep_selection_visible()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Moonlight Sonata").Click();
        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.UP);
        OpenEditorAndAssertDiscTitle(window, automation, "Beethoven Symphonies");
        CloseEditor(automation);

        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.DOWN);
        OpenEditorAndAssertDiscTitle(window, automation, "Beethoven Piano Sonatas");
        CloseEditor(automation);

        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.NEXT);
        OpenEditorAndAssertDiscTitle(window, automation, "Beethoven Piano Sonatas");
        CloseEditor(automation);

        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.PRIOR);
        OpenEditorAndAssertDiscTitle(window, automation, "Bela Bartok");
    }

    [Fact]
    public void Shift_vertical_arrows_extend_and_contract_only_adjacent_rows_from_visible_selection()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var grid = FindByAutomationId(window, "LibraryRowsGrid");

        WaitForGridText(window, "Symphony No. 5").Click();
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));
        grid.Focus();
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));
        PressShiftArrow(VirtualKeyShort.UP);
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", true),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));

        PressShiftArrow(VirtualKeyShort.DOWN);
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));

        PressShiftArrow(VirtualKeyShort.DOWN);
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", true));

        WaitForGridText(window, "Symphony No. 5").Click();
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));
        grid.Focus();
        PressShiftArrow(VirtualKeyShort.DOWN);
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", true));

        WaitForGridText(window, "Symphony No. 5").Click();
        grid.Focus();
        PressArrow(VirtualKeyShort.UP);
        PressArrow(VirtualKeyShort.DOWN);
        PressShiftArrow(VirtualKeyShort.DOWN);
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", true));
    }

    [Fact]
    public void Shift_click_uses_the_visible_anchor_after_ordinary_arrow_navigation()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Symphony No. 5").Click();
        ShiftClick(WaitForGridText(window, "Concerto for Orchestra"));
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", true),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));

        PressArrow(VirtualKeyShort.DOWN);
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", false),
            ("Moonlight Sonata", true));

        PressArrow(VirtualKeyShort.UP);
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", false),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));

        ShiftClick(WaitForGridText(window, "Concerto for Orchestra"));
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", true),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));

        PressArrow(VirtualKeyShort.DOWN);
        PressArrow(VirtualKeyShort.UP);
        PressArrow(VirtualKeyShort.DOWN);
        PressArrow(VirtualKeyShort.UP);
        ShiftClick(WaitForGridText(window, "Concerto for Orchestra"));
        WaitForGridSelection(
            window,
            ("Concerto for Orchestra", true),
            ("Symphony No. 5", true),
            ("Moonlight Sonata", false));
    }

    [Fact]
    public void Typed_jump_does_not_run_while_typing_in_search_box()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        searchBox.Focus();
        Keyboard.Type("beethoven");
        WaitForGridText(window, "Symphony No. 5");
        Keyboard.Type(" moonlight");
        WaitForGridText(window, "Moonlight Sonata");
        WaitUntil(() => !GridContainsText(window, "Symphony No. 5"));

        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();
        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Bela Bartok");
    }

    [Fact]
    public void Escape_in_search_box_clears_search_and_returns_keyboard_focus_to_view_pane()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        searchBox.Focus();
        Keyboard.Type("beethoven");
        WaitForGridText(window, "Symphony No. 5");

        Keyboard.Press(VirtualKeyShort.ESCAPE);
        WaitForGridText(window, "Concerto for Orchestra");
        WaitUntil(() => searchBox.Text.Length == 0);
        Keyboard.Press(VirtualKeyShort.END);
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();

        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Beethoven Piano Sonatas");
    }

    [Fact]
    public void Clear_search_button_clears_search_and_returns_keyboard_focus_to_view_pane()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        searchBox.Focus();
        Keyboard.Type("beethoven");
        WaitForGridText(window, "Symphony No. 5");
        WaitUntil(() => !GridContainsText(window, "Concerto for Orchestra"));

        WaitUntil(() =>
        {
            var clearSearch = FindByAutomationId(window, "ClearSearchButton").AsButton();
            if (!clearSearch.IsEnabled)
            {
                return false;
            }

            clearSearch.Invoke();
            return true;
        });
        WaitForGridText(window, "Concerto for Orchestra");
        WaitUntil(() => searchBox.Text.Length == 0);
        Keyboard.Press(VirtualKeyShort.END);
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();

        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Beethoven Piano Sonatas");
    }

    [Fact]
    public void Search_active_keyboard_navigation_starts_at_displayed_results_when_active_selection_is_not_visible()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        searchBox.Focus();
        Keyboard.Type("beethoven");
        WaitForGridText(window, "Symphony No. 5");
        WaitUntil(() => !GridContainsText(window, "Concerto for Orchestra"));

        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.DOWN);
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();

        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be(
                "Beethoven Piano Sonatas",
                "a missing displayed selection acts as the topmost displayed row before Down moves to the next row");
    }

    [Fact]
    public void Search_active_keyboard_navigation_starts_from_active_selection_when_it_is_displayed()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        searchBox.Focus();
        Keyboard.Type("beethoven");
        WaitForGridText(window, "Symphony No. 5").Click();

        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.DOWN);
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();

        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Beethoven Piano Sonatas");
    }

    [Fact]
    public void Search_active_keyboard_navigation_does_not_change_selection_when_result_is_empty()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra").Click();
        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        searchBox.Focus();
        Keyboard.Type("zzzzzz");
        WaitUntil(() => !GridContainsText(window, "Concerto for Orchestra"));

        FindByAutomationId(window, "LibraryRowsGrid").Focus();
        Keyboard.Press(VirtualKeyShort.DOWN);
        var editSelectionButton = FindByAutomationId(window, "EditSelectionButton").AsButton();
        WaitUntil(() => editSelectionButton.IsEnabled);
        editSelectionButton.Invoke();

        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Bela Bartok");
    }

    private static AutomationElement OpenManageGenres(AutomationElement window, AutomationElement desktop)
    {
        WaitUntilNotNull(() => window.FindFirstDescendant(condition => condition.ByAutomationId("SettingsButton"))
            is { IsEnabled: true } settings ? settings : null).AsButton().Invoke();
        var menu = WaitUntilNotNull(() => desktop.FindFirstDescendant(condition => condition.ByAutomationId("ManageGenresMenuItem"))
            is { IsEnabled: true } item ? item : null);
        menu.AsMenuItem().Invoke();
        return WaitForAutomationId(desktop, "ManageGenresWindow");
    }

    private static TextBox WaitForSourcePath(AutomationElement dialog, string value) => WaitUntilNotNull(() =>
        dialog.FindAllDescendants(condition => condition.ByAutomationId("GenreSourcePathInput"))
            .Select(element => element.AsTextBox()).FirstOrDefault(box => box.Text == value));

    private static void DragGenreRowAbove(ListBox list, ListBoxItem source, ListBoxItem destination)
    {
        // Selecting a clipped row scrolls the WPF list before the drag begins.
        WaitUntil(() => list.BoundingRectangle.Contains(source.BoundingRectangle)
            && list.BoundingRectangle.Contains(destination.BoundingRectangle) && !source.IsOffscreen && !destination.IsOffscreen);
        var target = destination.BoundingRectangle;
        Mouse.Drag(source.GetClickablePoint(), new System.Drawing.Point(target.Left + 36, target.Top + 3), MouseButton.Left);
    }

    private static UiTestApplication LaunchApplication(
        bool deepFolderTree = false,
        bool nonDefaultFolderTree = false,
        bool startInFolderTree = false,
        bool slowFolderTreePreparation = false,
        bool missingFolderTree = false,
        bool unavailableFolderTree = false,
        bool stagedFolderTree = false,
        bool unknownAcrossTiers = false)
    {
        var appPath = Path.Combine(AppContext.BaseDirectory, "Cadenza.exe");
        File.Exists(appPath).Should().BeTrue($"the WPF executable should be present at {appPath}");

        var startInfo = new ProcessStartInfo(appPath)
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false
        };
        startInfo.Environment["CADENZA_UI_TEST_MODE"] = "1";
        if (stagedFolderTree)
        {
            startInfo.Environment["CADENZA_UI_TEST_STAGED_FOLDER_TREE"] = "1";
        }
        if (deepFolderTree)
        {
            startInfo.Environment["CADENZA_UI_TEST_DEEP_FOLDER_TREE"] = "1";
        }

        if (nonDefaultFolderTree)
        {
            startInfo.Environment["CADENZA_UI_TEST_NON_DEFAULT_FOLDER_TREE"] = "1";
        }

        if (startInFolderTree)
        {
            startInfo.Environment["CADENZA_UI_TEST_START_FOLDER_TREE"] = "1";
        }

        if (slowFolderTreePreparation)
        {
            startInfo.Environment["CADENZA_UI_TEST_SLOW_FOLDER_TREE_PREPARATION"] = "1";
        }
        if (missingFolderTree)
        {
            startInfo.Environment["CADENZA_UI_TEST_MISSING_FOLDER_TREE"] = "1";
        }
        if (unavailableFolderTree)
        {
            startInfo.Environment["CADENZA_UI_TEST_UNAVAILABLE_FOLDER_TREE"] = "1";
        }
        if (unknownAcrossTiers)
        {
            startInfo.Environment["CADENZA_UI_TEST_UNKNOWN_TIERS"] = "1";
        }

        return new UiTestApplication(FlaUI.Core.Application.Launch(startInfo));
    }

    private static Window GetMainWindow(FlaUI.Core.Application app, UIA3Automation automation)
    {
        return WaitUntilNotNull(() => app.GetMainWindow(automation));
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(
        IntPtr windowHandle,
        int message,
        IntPtr wordParameter,
        IntPtr longParameter);

    private static AutomationElement FindByAutomationId(AutomationElement root, string automationId)
    {
        return root.FindFirstDescendant(condition => condition.ByAutomationId(automationId))
            ?? throw new InvalidOperationException($"Could not find automation id '{automationId}'.");
    }

    private static AutomationElement WaitForAutomationId(AutomationElement root, string automationId)
    {
        return WaitUntilNotNull(() => FindByAutomationId(root, automationId));
    }

    private static void OpenEditorAndAssertDiscTitle(
        AutomationElement window,
        UIA3Automation automation,
        string expectedTitle)
    {
        WaitUntil(() => FindByAutomationId(window, "EditSelectionButton").AsButton().IsEnabled);
        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();
        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be(expectedTitle);
    }

    private static void CloseEditor(UIA3Automation automation)
    {
        FindByAutomationId(automation.GetDesktop(), "EditorCancelButton").AsButton().Invoke();
        WaitUntil(() => !AutomationIdExists(automation.GetDesktop(), "DiscTitleBox"));
    }

    private static void ClickUnsavedChangesPromptButton(UIA3Automation automation, string buttonName)
    {
        var prompt = WaitForWindowTitle(automation.GetDesktop(), "Unsaved changes");
        WaitUntilNotNull(() => prompt.FindFirstDescendant(condition => condition.ByName(buttonName)))
            .AsButton()
            .Invoke();
    }

    private static void ReplaceTrackTitleWithKeyboard(UIA3Automation automation, string text)
    {
        var titleBox = WaitForAutomationId(automation.GetDesktop(), "TrackTitleBox");
        titleBox.Focus();
        Keyboard.Pressing(VirtualKeyShort.CONTROL);
        Keyboard.Press(VirtualKeyShort.KEY_A);
        Keyboard.Release(VirtualKeyShort.CONTROL);
        Keyboard.Type(text);
    }

    private static void OpenNeoclassicalFolderTree(AutomationElement window)
    {
        OpenGenreFolderTree(window, "Neoclassical");
    }

    private static void OpenGenreFolderTree(AutomationElement window, string genre)
    {
        var navigation = FindByAutomationId(window, "NavigationTree");
        FindTreeItemByText(navigation, "Music").Expand();
        var genreItem = FindTreeItemByText(navigation, genre);
        genreItem.Expand();
        WaitForText(genreItem, "folder tree").Click();
        WaitForAutomationId(window, "FolderTreeRowsGrid");
    }

    private static TreeItem FindTreeItemByText(AutomationElement root, string text)
    {
        var element = WaitForText(root, text);
        while (element is not null && element.ControlType != ControlType.TreeItem)
        {
            element = element.Parent;
        }

        return element?.AsTreeItem()
            ?? throw new InvalidOperationException($"Could not find tree item '{text}'.");
    }

    private static void PressShiftArrow(VirtualKeyShort key)
    {
        SendArrow(key, shift: true);
    }

    private static void ShiftClick(AutomationElement element)
    {
        using (Keyboard.Pressing(VirtualKeyShort.LSHIFT))
        {
            Wait.UntilInputIsProcessed();
            element.Click();
            Wait.UntilInputIsProcessed();
        }

        Wait.UntilInputIsProcessed();
    }

    private static void PressArrow(VirtualKeyShort key)
    {
        SendArrow(key, shift: false);
    }

    private static void SendArrow(VirtualKeyShort key, bool shift)
    {
        var keys = key switch
        {
            VirtualKeyShort.UP => "{UP}",
            VirtualKeyShort.DOWN => "{DOWN}",
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, null)
        };

        System.Windows.Forms.SendKeys.SendWait(shift ? $"+{keys}" : keys);
        Wait.UntilInputIsProcessed();
    }

    private static AutomationElement WaitForWindowTitle(AutomationElement root, string title)
    {
        return WaitUntilNotNull(() => root.FindFirstDescendant(condition => condition.ByName(title)));
    }

    private static AutomationElement WaitForText(AutomationElement root, string text)
    {
        return WaitUntilNotNull(() => root.FindFirstDescendant(condition => condition.ByText(text)));
    }

    private static void WaitForCatalogPlaybackHandoff(Window window)
    {
        // Catalog playback may prepend its first-file fallback explanation to the handoff.
        const string handoff = "UI test handed the physical file to the Windows default music player";
        var status = WaitForAutomationId(window, "StatusMessage");
        try
        {
            TestWait.Until(() => status.Name.EndsWith(handoff, StringComparison.Ordinal));
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException($"Catalog playback did not report its handoff. Last status was '{status.Name}'.", exception);
        }
    }

    private static AutomationElement WaitForGridText(AutomationElement window, string text)
    {
        return WaitUntilNotNull(() =>
        {
            var grid = FindByAutomationId(window, "LibraryRowsGrid");
            return grid.FindFirstDescendant(condition => condition.ByText(text));
        });
    }

    private static bool GridContainsText(AutomationElement window, string text)
    {
        var grid = FindByAutomationId(window, "LibraryRowsGrid");
        return grid.FindAllDescendants(condition => condition.ByText(text)).Length > 0;
    }

    private static bool GridTextIsSelected(AutomationElement window, string text)
    {
        var grid = FindByAutomationId(window, "LibraryRowsGrid");
        return ElementTextIsSelected(grid, text);
    }

    private static bool ElementTextIsSelected(AutomationElement root, string text)
    {
        var element = root.FindFirstDescendant(condition => condition.ByText(text));

        while (element is not null)
        {
            if (element.Patterns.SelectionItem.IsSupported)
            {
                return element.Patterns.SelectionItem.Pattern.IsSelected.Value;
            }

            element = element.Parent;
        }

        return false;
    }

    private static void WaitForGridSelection(
        AutomationElement window,
        params (string Text, bool IsSelected)[] expectedRows)
    {
        try
        {
            TestWait.Until(
                () => expectedRows.All(
                    row => GridTextIsSelected(window, row.Text) == row.IsSelected),
                "The expected grid selection was not reached.");
            return;
        }
        catch (TimeoutException exception)
        {
            var actualSelection = string.Join(
                ", ",
                expectedRows.Select(row => $"{row.Text}={GridTextIsSelected(window, row.Text)}"));

            throw new TimeoutException(
                $"The expected grid selection was not reached. Actual: {actualSelection}.",
                exception);
        }
    }

    private static bool AutomationIdExists(AutomationElement root, string automationId)
    {
        return root.FindFirstDescendant(condition => condition.ByAutomationId(automationId)) is not null;
    }

    private static T WaitUntilNotNull<T>(Func<T?> action)
        where T : class
    {
        T? result = null;
        WaitUntil(() =>
        {
            result = action();
            return result is not null;
        });

        return result!;
    }

    private static void WaitUntil(Func<bool> condition) =>
        TestWait.Until(condition, "The expected UI state was not reached.");

    // Owns the desktop application's automation process for the duration of one UI test.
    private sealed class UiTestApplication : IDisposable
    {
        private readonly int processId;

        public UiTestApplication(FlaUI.Core.Application application)
        {
            Application = application;
            processId = application.ProcessId;
        }

        public FlaUI.Core.Application Application { get; }

        public void Dispose()
        {
            try
            {
                Process process;
                try
                {
                    process = Process.GetProcessById(processId);
                }
                catch (ArgumentException)
                {
                    return;
                }

                using (process)
                {
                    if (process.HasExited)
                    {
                        return;
                    }

                    _ = process.CloseMainWindow();
                    if (!process.WaitForExit(2000))
                    {
                        process.Kill(entireProcessTree: true);
                        _ = process.WaitForExit(2000);
                    }
                }
            }
            finally
            {
                Application.Dispose();
            }
        }
    }
}

// Serializes tests that share the Windows desktop and can affect each other's input or focus.
[CollectionDefinition("WPF UI automation", DisableParallelization = true)]
public sealed class WpfUiAutomationCollection;
