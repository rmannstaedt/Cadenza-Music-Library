using FluentAssertions;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Linq;
using Cadenza.Application.Models;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Checks WPF wiring and accessible states that connect the Folder Tree workspace to its visual hosts.
public sealed class FolderTreeWpfMechanicsTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    [Fact]
    public void Main_window_hosts_docked_panes_from_workspace_and_routes_double_click_detach()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var tabs = document.Descendants(Presentation + "TabControl")
            .Single(element => (string?)element.Attribute("Name") == "FolderTreeTabs"
                || (string?)element.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name") == "FolderTreeTabs");

        ((string?)tabs.Attribute("ItemsSource")).Should().Be("{Binding FolderTree.DockedPanes}");
        ((string?)tabs.Attribute("SelectedItem")).Should().Be("{Binding FolderTree.SelectedPane}");
        ((string?)tabs.Attribute("PreviewKeyDown")).Should().Be("OnFolderTreeTabsPreviewKeyDown");
        ((string?)tabs.Attribute("PreviewMouseDoubleClick")).Should().Be("OnFolderTreeTabPreviewMouseDoubleClick");
        tabs.Descendants().Should().Contain(element => element.Name.LocalName == "FolderTreePane");
        document.Descendants()
            .Should().ContainSingle(element => element.Name.LocalName == "FolderTreePane");
    }

    [Fact]
    public void Folder_tree_loading_surface_exposes_truthful_accessible_background_activity()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var status = FindByAutomationId(document, "FolderTreePreparationStatus");
        var progress = FindByAutomationId(document, "FolderTreePreparationProgress");

        ((string?)status.Attribute("Text")).Should().Be("{Binding FolderTree.PreparationStatus}");
        ((string?)status.Attribute("AutomationProperties.LiveSetting")).Should().Be("Polite");
        ((string?)progress.Attribute("IsIndeterminate")).Should().Be("True");
        ((string?)progress.Attribute("AutomationProperties.Name"))
            .Should().Contain("loading in the background");
    }

    [Fact]
    public void Reusable_pane_exposes_stable_columns_explicit_refresh_and_conversion_preview_commands()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Controls", "FolderTreePane.xaml")));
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
                "{Binding ForgetSelectedLocationsCommand}",
                "{Binding ConvertToTrailingHashCommand}",
                "{Binding ConvertToLeadingCommand}");
        document.Descendants(Presentation + "GroupStyle").Should().HaveCount(2);
        var grid = document.Descendants(Presentation + "DataGrid")
            .Single(element => (string?)element.Attribute("Name") == "RowsGrid"
                || (string?)element.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name") == "RowsGrid");
        ((string?)grid.Attribute("Sorting")).Should().Be("OnSorting");
        ((string?)grid.Attribute("MouseDoubleClick")).Should().Be("OnRowsGridMouseDoubleClick");
        document.Root!.Attribute("PreviewKeyDown")?.Value.Should().Be("OnPanePreviewKeyDown");
        document.Descendants(Presentation + "DataGridTextColumn")
            .Should().OnlyContain(column => !string.IsNullOrWhiteSpace((string?)column.Attribute("SortMemberPath")));
        var scopeText = FindByAutomationId(document, "FolderTreeScopeText");
        ((string?)scopeText.Attribute("Text")).Should().Be("{Binding ScopeText}");
        ((string?)scopeText.Attribute("FontSize")).Should().Be("{DynamicResource TextSize.Emphasis}");
        var searchLabel = FindByAutomationId(document, "FolderTreeSearchLabel");
        var searchBox = FindByAutomationId(document, "FolderTreeSearchBox");
        var clearSearch = FindByAutomationId(document, "FolderTreeClearSearchButton");
        var trailingConversion = FindByAutomationId(document, "FolderTreeConvertToTrailingHashButton");
        var leadingConversion = FindByAutomationId(document, "FolderTreeConvertToLeadingButton");
        var play = FindByAutomationId(document, "FolderTreePlayInMusicPlayerButton");
        var reveal = FindByAutomationId(document, "FolderTreeRevealInFileManagerButton");
        var notes = FindByAutomationId(document, "FolderTreePreviewManagedNotesButton");
        var forget = FindByAutomationId(document, "FolderTreeForgetSelectedLocationsButton");
        var status = FindByAutomationId(document, "FolderTreeStatusText");
        var refreshSelected = FindByAutomationId(document, "FolderTreeRefreshSelectedButton");
        var refreshTab = FindByAutomationId(document, "FolderTreeRefreshTabButton");
        ((string?)searchLabel.Attribute("Content")).Should().Be("Search");
        ((string?)searchLabel.Attribute("Target")).Should().Be("{Binding ElementName=FolderTreeSearchBox}");
        searchBox.Parent.Should().BeSameAs(clearSearch.Parent)
            .And.BeSameAs(trailingConversion.Parent)
            .And.BeSameAs(leadingConversion.Parent);
        ((string?)searchBox.Attribute("PreviewKeyDown")).Should().Be("OnSearchBoxPreviewKeyDown");
        ((string?)clearSearch.Attribute("Command")).Should().Be("{Binding ClearSearchCommand}");
        ((string?)clearSearch.Attribute("Click")).Should().Be("OnClearSearchButtonClick");
        play.Parent.Should().BeSameAs(reveal.Parent).And.BeSameAs(notes.Parent).And.BeSameAs(forget.Parent);
        ((string?)forget.Attribute("Visibility")).Should()
            .Be("{Binding IsMissing, Converter={StaticResource BooleanToVisibilityConverter}}");
        refreshSelected.Parent.Should().BeSameAs(refreshTab.Parent);
        ((string?)refreshTab.Attribute("Content")).Should().Be("{Binding RefreshAllLabel}");
        GridColumn(play.Parent!).Should().BeLessThan(GridColumn(status));
        GridColumn(status).Should().BeLessThan(GridColumn(refreshSelected.Parent!));
        ((string?)reveal.Attribute("Content")).Should().Be("Open folder");
        ((string?)reveal.Attribute("AutomationProperties.Name")).Should().Contain("file manager");
        GridColumn(searchLabel).Should().Be(0);
        GridColumn(searchBox).Should().Be(1);
        GridColumn(clearSearch).Should().Be(2);
        GridColumn(trailingConversion).Should().Be(4);
        GridColumn(trailingConversion).Should().BeLessThan(GridColumn(leadingConversion));
        ((string?)clearSearch.Attribute("Margin")).Should().Be("0,0,24,0");
        File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Mechanics", "FolderTreeBottomScrollReserve.cs")))
            .Should().Contain("FindDescendant<VirtualizingStackPanel>")
            .And.Contain("panel.Margin");
    }

    [Fact]
    public void Folder_tree_double_click_edits_the_clicked_catalog_repair_row()
    {
        WpfTestThread.Run(() =>
        {
            var issue = new CatalogRepairIssue("Enter a composer or performer.", 654, 1, "Baroque",
                DiscId: 42, TrackId: 70);
            var repair = new FolderTreeRowViewModel(42, 654, 1, "Dawn Chorus", "", "", "", "0654 Dawn Chorus",
                issue.Reason, null, Category: "654: Dawn Chorus") { RepairIssue = issue };
            var diagnostic = new FolderTreeRowViewModel(null, 0, null, "Storage evidence", "", "", "", "Unsafe path",
                "The restored path is unsafe.", null, Category: "Storage evidence")
            {
                RepairIssue = new CatalogRepairIssue("The restored path is unsafe.")
            };
            var edited = new List<FolderTreeRowViewModel>();
            var viewModel = new FolderTreePaneViewModel(
                "BaroqueErrors", "ERRORS", "", null, (_, _) => Task.CompletedTask, _ => { }, _ => { }, (_, _, _) => { },
                kind: FolderTreePaneKind.Errors,
                editCatalogEntryAsync: row =>
                {
                    edited.Add(row);
                    return Task.CompletedTask;
                });
            viewModel.SetRows([repair, diagnostic]);

            var pane = new FolderTreePane { DataContext = viewModel };
            var grid = (DataGrid)pane.FindName("RowsGrid");
            grid.ItemsSource = viewModel.RowsView;
            grid.SelectedItem = diagnostic;
            grid.SelectedItem.Should().BeSameAs(diagnostic);

            RaiseDoubleClick(diagnostic, MouseButton.Left).Should().BeFalse();
            RaiseDoubleClick(repair, MouseButton.Right).Should().BeFalse();
            edited.Should().BeEmpty();

            RaiseDoubleClick(repair, MouseButton.Left).Should().BeTrue();
            edited.Should().ContainSingle().Which.Should().BeSameAs(repair);

            bool RaiseDoubleClick(FolderTreeRowViewModel row, MouseButton button)
            {
                // WPF delivers the direct event to the grid with the clicked row as the original source.
                var input = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button)
                {
                    RoutedEvent = Control.MouseDoubleClickEvent,
                    Source = new DataGridRow { Item = row }
                };
                grid.RaiseEvent(input);
                return input.Handled;
            }
        });
    }

    [Fact]
    public void Managed_notes_preview_shows_complete_read_only_content_and_one_explicit_write_action()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "ManagedNotesPreviewWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "FolderTransformationPreviewWindow.xaml")));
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
        var previewWindowSource = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "FolderTransformationPreviewWindow.xaml.cs")));
        previewWindowSource.Should().Contain("viewModel.SelectedEntry = null")
            .And.Contain("FindVisualAncestor<DataGridRow>")
            .And.NotContain("Move(")
            .And.NotContain("Directory.Move");
        File.ReadAllText(FindRepositoryFile(Path.Combine(
                "src", "Presentation", "ViewModels", "AudioFolderTransformationPreviewViewModel.cs")))
            .Should().NotContain("Move(").And.NotContain("Directory.Move");
    }

    [Fact]
    public void Detached_window_supports_reusable_pane_drag_drop_highlight_and_accessible_reattach()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "DetachedFolderTreeWindow.xaml")));
        document.Descendants().Should().Contain(element => element.Name.LocalName == "FolderTreePane");
        document.Descendants(Presentation + "Button").Should().Contain(button =>
            (string?)button.Attribute("Command") == "{Binding ReattachCommand}");
    }

    [Fact]
    public void Editor_filepath_fields_are_read_only_and_each_retained_folder_has_an_accessible_file_manager_action()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
        var discPaths = FindByAutomationId(document, "DiscFilePathsBox");
        var heading = FindByAutomationId(document, "DiscFilepathsHeading");
        var refresh = FindByAutomationId(document, "RefreshFilepathsButton");
        var locationPath = FindByAutomationId(document, "DiscFileLocationPathBox");
        var reveal = FindByAutomationId(document, "RevealDiscLocationInFileManagerButton");

        ((string?)discPaths.Attribute("IsReadOnly")).Should().Be("True");
        ((string?)discPaths.Attribute("Text")).Should().Contain("Mode=OneWay");
        ((string?)heading.Attribute("Text")).Should().Be("Disc filepaths");
        document.Descendants(Presentation + "TextBlock")
            .Should().ContainSingle(element => (string?)element.Attribute("Text") == "Disc filepaths");
        GridColumn(discPaths.Parent!).Should().Be(0);
        ((string?)discPaths.Parent!.Attribute("Grid.ColumnSpan")).Should().Be("2");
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
