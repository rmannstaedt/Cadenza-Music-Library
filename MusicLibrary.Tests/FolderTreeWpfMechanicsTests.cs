using FluentAssertions;
using System.Xml.Linq;

namespace MusicLibrary.Tests;

public sealed class FolderTreeWpfMechanicsTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    [Fact]
    public void Main_window_hosts_docked_panes_from_workspace_and_routes_double_click_detach()
    {
        var document = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        var tabs = document.Descendants(Presentation + "TabControl")
            .Single(element => (string?)element.Attribute("Name") == "FolderTreeTabs"
                || (string?)element.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name") == "FolderTreeTabs");

        ((string?)tabs.Attribute("ItemsSource")).Should().Be("{Binding FolderTree.DockedPanes}");
        ((string?)tabs.Attribute("SelectedItem")).Should().Be("{Binding FolderTree.SelectedPane}");
        ((string?)tabs.Attribute("PreviewKeyDown")).Should().Be("OnFolderTreeTabsPreviewKeyDown");
        ((string?)tabs.Attribute("PreviewMouseDoubleClick")).Should().Be("OnFolderTreeTabPreviewMouseDoubleClick");
        tabs.Descendants().Should().Contain(element => element.Name.LocalName == "FolderTreePane");
    }

    [Fact]
    public void Reusable_pane_exposes_stable_columns_explicit_refresh_and_conversion_preview_commands()
    {
        var document = XDocument.Load(FindRepositoryFile("FolderTreePane.xaml"));
        var headers = document.Descendants(Presentation + "DataGridTextColumn")
            .Select(column => (string?)column.Attribute("Header"))
            .ToArray();

        headers.Should().Equal(
            "CD track", "File path", "Status");
        document.Descendants(Presentation + "Button")
            .Select(button => (string?)button.Attribute("Command"))
            .Should().Contain(
                "{Binding RefreshSelectedCommand}",
                "{Binding RefreshCurrentTabCommand}",
                "{Binding RevealInFileManagerCommand}",
                "{Binding PlayInMusicPlayerCommand}",
                "{Binding PreviewManagedNotesCommand}",
                "{Binding ConvertToTrailingHashCommand}",
                "{Binding ConvertToLeadingCommand}");
        document.Descendants(Presentation + "GroupStyle").Should().HaveCount(2);
        var grid = document.Descendants(Presentation + "DataGrid")
            .Single(element => (string?)element.Attribute("Name") == "RowsGrid"
                || (string?)element.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name") == "RowsGrid");
        ((string?)grid.Attribute("Sorting")).Should().Be("OnSorting");
        document.Root!.Attribute("PreviewKeyDown")?.Value.Should().Be("OnPanePreviewKeyDown");
        document.Descendants(Presentation + "DataGridTextColumn")
            .Should().OnlyContain(column => !string.IsNullOrWhiteSpace((string?)column.Attribute("SortMemberPath")));
        var scopeText = FindByAutomationId(document, "FolderTreeScopeText");
        ((string?)scopeText.Attribute("Text")).Should().Be("{Binding ScopeText}");
        ((string?)scopeText.Attribute("FontSize")).Should().Be("{DynamicResource TextSize.Emphasis}");
        var searchLabel = FindByAutomationId(document, "FolderTreeSearchLabel");
        var searchBox = FindByAutomationId(document, "FolderTreeSearchBox");
        var trailingConversion = FindByAutomationId(document, "FolderTreeConvertToTrailingHashButton");
        var leadingConversion = FindByAutomationId(document, "FolderTreeConvertToLeadingButton");
        var play = FindByAutomationId(document, "FolderTreePlayInMusicPlayerButton");
        var reveal = FindByAutomationId(document, "FolderTreeRevealInFileManagerButton");
        var notes = FindByAutomationId(document, "FolderTreePreviewManagedNotesButton");
        var status = FindByAutomationId(document, "FolderTreeStatusText");
        var refreshSelected = FindByAutomationId(document, "FolderTreeRefreshSelectedButton");
        var refreshTab = FindByAutomationId(document, "FolderTreeRefreshTabButton");
        ((string?)searchLabel.Attribute("Content")).Should().Be("Search");
        ((string?)searchLabel.Attribute("Target")).Should().Be("{Binding ElementName=FolderTreeSearchBox}");
        searchBox.Parent.Should().BeSameAs(trailingConversion.Parent).And.BeSameAs(leadingConversion.Parent);
        play.Parent.Should().BeSameAs(reveal.Parent).And.BeSameAs(notes.Parent);
        refreshSelected.Parent.Should().BeSameAs(refreshTab.Parent);
        GridColumn(play.Parent!).Should().BeLessThan(GridColumn(status));
        GridColumn(status).Should().BeLessThan(GridColumn(refreshSelected.Parent!));
        ((string?)reveal.Attribute("Content")).Should().Be("Open folder");
        ((string?)reveal.Attribute("AutomationProperties.Name")).Should().Contain("file manager");
        GridColumn(searchBox).Should().BeLessThan(GridColumn(trailingConversion));
        GridColumn(trailingConversion).Should().BeLessThan(GridColumn(leadingConversion));
        var paneSource = File.ReadAllText(FindRepositoryFile("FolderTreePane.xaml.cs"));
        paneSource.Should().NotContain("RefreshCurrentTabCommand.Execute")
            .And.Contain("rowsGridViewManager.SelectAndAlignGroupAtTopAsync(")
            .And.Contain("viewModel.CompletePendingSelection(requestId, success)")
            .And.Contain("DataContextChanged += OnDataContextChanged")
            .And.Contain("ActivateViewModel(viewModel)")
            .And.Contain("public bool TryHandleNavigationKey(")
            .And.Contain("return rowsGridViewManager.HandleNavigationKey(e)");
        var mainWindowSource = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        mainWindowSource.Should()
            .Contain("pane.TryHandleNavigationKey(e)")
            .And.Contain("viewModel.IsFolderTreeActive")
            .And.Contain("IsFolderTreeRowsNavigationKey(e)")
            .And.Contain("HandleFolderTreeRowsNavigationKey(e)");

        var gridManagerSource = File.ReadAllText(FindRepositoryFile("FolderTreeRowsGridViewManager.cs"));
        gridManagerSource.Should().ContainAll(
            "Key.Up",
            "Key.Down",
            "Key.PageUp",
            "Key.PageDown",
            "Key.Home",
            "Key.End",
            "TryAlignGroupFromAnchor",
            "AlignRowToViewportTop",
            "rowsGrid.Items.MoveCurrentTo(row)",
            "rowsGrid.CurrentCell = new DataGridCellInfo(row, firstVisibleColumn)",
            "ScheduleStableAlignmentVerification",
            "DispatcherPriority.ContextIdle",
            "IsStableAlignment",
            "TryEnsureGroupContext",
            "FolderCategory");
        document.Descendants(Presentation + "Setter")
            .Where(setter => (string?)setter.Attribute("Property") == "Margin")
            .Select(setter => (string?)setter.Attribute("Value"))
            .Where(margin => margin?.Contains(
                "FolderTreeBottomScrollReserveConverter",
                StringComparison.Ordinal) == true)
            .Should().ContainSingle();
        File.ReadAllText(FindRepositoryFile("Presentation/ViewModels/FolderTreePaneViewModel.cs"))
            .Should().Contain("orderedRows[^1] = orderedRows[^1] with { HasTrailingViewportReserve = true }");
    }

    [Fact]
    public void Managed_notes_preview_shows_complete_read_only_content_and_one_explicit_write_action()
    {
        var document = XDocument.Load(FindRepositoryFile("ManagedNotesPreviewWindow.xaml"));
        var content = FindByAutomationId(document, "ManagedNotesPreviewContent");
        var write = FindByAutomationId(document, "PerformManagedNotesWriteButton");

        ((string?)content.Attribute("IsReadOnly")).Should().Be("True");
        ((string?)content.Attribute("Text")).Should().Contain("SelectedContent");
        ((string?)write.Attribute("Command")).Should().Be("{Binding PerformWriteCommand}");
        document.Descendants(Presentation + "CheckBox").Should().BeEmpty();
        document.ToString().Should().Contain("unmanaged filename collisions are never overwritten");
    }

    [Fact]
    public void Transformation_preview_exposes_centered_guidance_and_journaled_execution_actions()
    {
        var document = XDocument.Load(FindRepositoryFile("FolderTransformationPreviewWindow.xaml"));
        var buttons = document.Descendants(Presentation + "Button").ToArray();

        FindByAutomationId(document, "FolderTransformationPreviewEntriesGrid")
            .Attribute("IsReadOnly")!.Value.Should().Be("True");
        FindByAutomationId(document, "FolderTransformationPreviewEntriesGrid")
            .Attribute("PreviewMouseLeftButtonDown")!.Value.Should().Be("OnEntriesGridPreviewMouseLeftButtonDown");
        FindByAutomationId(document, "FolderTransformationPreviewEntriesGrid")
            .Attribute("AutomationProperties.HelpText")!.Value.Should().Contain("Click the selected folder again");
        document.Descendants(Presentation + "CheckBox").Should().BeEmpty();
        document.Descendants(Presentation + "DataGridTemplateColumn")
            .Should().NotContain(column => (string?)column.Attribute("Header") == "Apply");
        document.Descendants(Presentation + "DataGridTextColumn")
            .Should().OnlyContain(column => (string?)column.Attribute("IsReadOnly") == "True");
        var guidance = document.Descendants(Presentation + "TextBlock")
            .Single(element => element.Attribute("Text")?.Value.StartsWith(
                "Review the folders carefully",
                StringComparison.Ordinal) == true);
        guidance.Parent!.Attribute("HorizontalAlignment")!.Value.Should().Be("Center");
        guidance.Attribute("Text")!.Value.Should().Contain("never overwrites a target");
        document.Descendants(Presentation + "TextBlock")
            .Should().ContainSingle(element =>
                element.Attribute("Text") != null
                && element.Attribute("Text")!.Value.Contains("Pause FreeFileSync", StringComparison.Ordinal));
        var noSelectionGuidance = FindByAutomationId(
            document,
            "FolderTransformationPreviewNoSelectionGuidance");
        noSelectionGuidance.Attribute("Text")!.Value.Should().Contain("All affected files are shown");
        FindByAutomationId(document, "FolderTransformationPreviewSelectedFolderDetails")
            .Descendants(Presentation + "DataTrigger")
            .Should().ContainSingle(trigger => (string?)trigger.Attribute("Value") == "{x:Null}");
        document.Descendants(Presentation + "TextBlock")
            .Should().ContainSingle(element =>
                (string?)element.Attribute("Text") == "{Binding SafetyResultHeading}");
        FindByAutomationId(document, "FolderTransformationPreviewSafetyDetail")
            .Attribute("Text")!.Value.Should().Be("{Binding SafetyResultDetail}");
        document.Descendants(Presentation + "TextBlock")
            .Should().ContainSingle(element => (string?)element.Attribute("Text") == "Execution status");
        FindByAutomationId(document, "FolderTransformationPreviewPhysicalFiles")
            .Attribute("ItemsSource")!.Value.Should().Contain("AffectedFileGroups");
        FindByAutomationId(document, "FolderTransformationPreviewEntryId")
            .Should().NotBeNull();
        var perform = FindByAutomationId(document, "PerformFolderTransformationButton");
        perform.Attribute("Command")!.Value.Should().Be("{Binding PerformRenameCommand}");
        perform.Attribute("Content")!.Value.Should().Be("Perform rename");
        FindByAutomationId(document, "PreviewReverseFolderTransformationButton")
            .Attribute("Command")!.Value.Should().Be("{Binding PreviewReverseCommand}");
        FindByAutomationId(document, "CloseFolderTransformationPreviewButton")
            .Attribute("Content")!.Value.Should().Be("Close");
        var previewWindowSource = File.ReadAllText(FindRepositoryFile("FolderTransformationPreviewWindow.xaml.cs"));
        previewWindowSource.Should().Contain("viewModel.SelectedEntry = null")
            .And.Contain("FindVisualAncestor<DataGridRow>")
            .And.NotContain("Move(")
            .And.NotContain("Directory.Move");
        File.ReadAllText(FindRepositoryFile(Path.Combine(
                "Presentation", "ViewModels", "AudioFolderTransformationPreviewViewModel.cs")))
            .Should().NotContain("Move(").And.NotContain("Directory.Move");
    }

    [Fact]
    public void Detached_window_supports_reusable_pane_drag_drop_highlight_and_accessible_reattach()
    {
        var document = XDocument.Load(FindRepositoryFile("DetachedFolderTreeWindow.xaml"));
        var source = File.ReadAllText(FindRepositoryFile("DetachedFolderTreeWindow.xaml.cs"));
        var mainSource = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));

        document.Descendants().Should().Contain(element => element.Name.LocalName == "FolderTreePane");
        document.Descendants(Presentation + "Button").Should().Contain(button =>
            (string?)button.Attribute("Command") == "{Binding ReattachCommand}");
        source.Should().Contain("DragMove()");
        source.Should().Contain("setDropHighlight");
        mainSource.Should().Contain("IsPointerOverFolderTreeTabStrip");
        mainSource.Should().Contain("SetFolderTreeDropHighlight");
    }

    [Fact]
    public void Editor_filepath_fields_are_read_only_and_each_retained_folder_has_an_accessible_file_manager_action()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var discPaths = FindByAutomationId(document, "DiscFilePathsBox");
        var refresh = FindByAutomationId(document, "RefreshFilepathsButton");
        var locationPath = FindByAutomationId(document, "DiscFileLocationPathBox");
        var reveal = FindByAutomationId(document, "RevealDiscLocationInFileManagerButton");

        ((string?)discPaths.Attribute("IsReadOnly")).Should().Be("True");
        ((string?)discPaths.Attribute("Text")).Should().Contain("Mode=OneWay");
        ((string?)refresh.Attribute("ToolTip")).Should().Contain("Rescan the selected disc folders");
        ((string?)refresh.Attribute("Content")).Should().NotContain("Refresh");
        ((string?)locationPath.Attribute("IsReadOnly")).Should().Be("True");
        ((string?)reveal.Attribute("Command")).Should().Be("{Binding RevealInFileManagerCommand}");
        ((string?)reveal.Attribute("AutomationProperties.Name")).Should().Contain("FileManagerAutomationName");
        ((string?)reveal.Attribute("Content")).Should().Be("Open folder");
    }

    private static XElement FindByAutomationId(XDocument document, string automationId)
    {
        var automation = XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml/presentation") + "AutomationProperties.AutomationId";
        return document.Descendants().Single(element =>
            element.Attributes().Any(attribute =>
                attribute.Name.LocalName == automation.LocalName && attribute.Value == automationId));
    }

    private static int GridRow(XElement element) =>
        int.TryParse((string?)element.Attribute("Grid.Row"), out var row) ? row : 0;

    private static int GridColumn(XElement element) =>
        int.TryParse((string?)element.Attribute("Grid.Column"), out var column) ? column : 0;

    private static string FindRepositoryFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException(relativePath);
    }
}
