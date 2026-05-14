using System.Xml.Linq;
using FluentAssertions;

namespace MusicLibrary.Tests;

public sealed class WpfViewPaneMechanicsTests
{
    private static readonly XNamespace PresentationNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void View_pane_data_grid_is_configured_for_row_selection_only()
    {
        var dataGrid = LoadLibraryRowsGrid();

        dataGrid.Attribute("SelectionMode")?.Value.Should().Be("Single");
        dataGrid.Attribute("SelectionUnit")?.Value.Should().Be("FullRow");
    }

    [Fact]
    public void Main_window_is_resizable_with_defined_minimum_size()
    {
        var document = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        var window = document.Descendants(PresentationNamespace + "Window").Single();

        window.Attribute("ResizeMode")?.Value.Should().NotBe("NoResize");
        window.Attribute("MinWidth")?.Value.Should().Contain("WindowBoundsPlacement.MinimumWidth");
        window.Attribute("MinHeight")?.Value.Should().Contain("WindowBoundsPlacement.MinimumHeight");
    }

    [Fact]
    public void View_pane_group_templates_are_expanded_and_not_collapsible()
    {
        var dataGrid = LoadLibraryRowsGrid();
        var groupStyles = dataGrid
            .Descendants(PresentationNamespace + "GroupStyle")
            .ToArray();

        groupStyles.Should().NotBeEmpty();
        groupStyles.Should().OnlyContain(groupStyle =>
            groupStyle.Descendants(PresentationNamespace + "ItemsPresenter").Any());
        groupStyles.Should().OnlyContain(groupStyle =>
            !groupStyle.Descendants(PresentationNamespace + "Expander").Any()
            && !groupStyle.Descendants(PresentationNamespace + "ToggleButton").Any());
    }

    [Fact]
    public void View_pane_disables_header_sorting_and_column_visibility_or_order_changes()
    {
        var dataGrid = LoadLibraryRowsGrid();

        dataGrid.Attribute("CanUserSortColumns")?.Value.Should().Be("False");
        dataGrid.Attribute("AutoGenerateColumns")?.Value.Should().Be("False");
        dataGrid.Attribute("CanUserReorderColumns")?.Value.Should().Be("False");
        dataGrid.Descendants(PresentationNamespace + "ContextMenu").Should().BeEmpty();
    }

    [Fact]
    public void View_pane_keyboard_routing_includes_full_navigation_key_map()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));

        source.Should().Contain("case Key.Up:");
        source.Should().Contain("case Key.Down:");
        source.Should().Contain("case Key.PageUp:");
        source.Should().Contain("case Key.PageDown:");
        source.Should().Contain("case Key.Home:");
        source.Should().Contain("case Key.End:");
        source.Should().Contain("case Key.Left:");
        source.Should().Contain("case Key.Right:");
        source.Should().Contain("if (key == Key.Home)");
        source.Should().Contain("if (key == Key.End)");
        source.Should().Contain("scrollViewer.ScrollToLeftEnd();");
        source.Should().Contain("ScrollLibraryRowsHorizontally(scrollViewer, -1);");
        source.Should().Contain("ScrollLibraryRowsHorizontally(scrollViewer, 1);");
    }

    [Fact]
    public void Editor_text_boxes_apply_practical_input_length_limits()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var textBoxes = document.Descendants(PresentationNamespace + "TextBox").ToArray();

        FindTextBox(textBoxes, "DiscTitleBox").Attribute("MaxLength")?.Value.Should().Be("256");
        FindTextBox(textBoxes, "TrackTitleBox").Attribute("MaxLength")?.Value.Should().Be("256");
        FindTextBox(textBoxes, "DiscLabelBox").Attribute("MaxLength")?.Value.Should().Be("256");
        HasBoundTextBoxMaxLength(textBoxes, "SelectedTrack.Composer", "256").Should().BeTrue();
        HasBoundTextBoxMaxLength(textBoxes, "SelectedTrack.Opus", "128").Should().BeTrue();
        HasBoundTextBoxMaxLength(textBoxes, "SelectedTrack.Artist", "512").Should().BeTrue();
        HasBoundTextBoxMaxLength(textBoxes, "SelectedTrack.PerformedBy", "1024").Should().BeTrue();
    }

    private static XElement LoadLibraryRowsGrid()
    {
        var document = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        return document
            .Descendants(PresentationNamespace + "DataGrid")
            .Single(element => element.Attribute(XamlNamespace + "Name")?.Value == "LibraryRowsGrid");
    }

    private static XElement FindTextBox(IEnumerable<XElement> textBoxes, string automationId)
    {
        return textBoxes.Single(element =>
            element.Attributes().Any(attribute =>
                attribute.Name.LocalName is "AutomationId" or "AutomationProperties.AutomationId" or "Name"
                && attribute.Value == automationId));
    }

    private static bool HasBoundTextBoxMaxLength(
        IEnumerable<XElement> textBoxes,
        string bindingPath,
        string maxLength)
    {
        return textBoxes.Any(element =>
            (element.Attribute("Text")?.Value.Contains(bindingPath) ?? false)
            && element.Attribute("MaxLength")?.Value == maxLength);
    }

    private static string FindRepositoryFile(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, fileName);

            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Could not find {fileName} from {AppContext.BaseDirectory}.");
    }
}
