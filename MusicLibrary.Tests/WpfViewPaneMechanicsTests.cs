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

        dataGrid.Attribute("SelectionMode")?.Value.Should().Be("Extended");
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
        HasBoundTextBoxMaxLength(textBoxes, "SelectedTrack.Opus", "128").Should().BeTrue();
        HasBoundTextBoxMaxLength(textBoxes, "SelectedTrack.PerformedBy", "1024").Should().BeTrue();
    }

    [Fact]
    public void Editor_filed_under_uses_composer_lookup_dropdown_rules()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var comboBox = document
            .Descendants(PresentationNamespace + "ComboBox")
            .Single(element => HasAutomationId(element, "FiledUnderBox"));

        comboBox.Attribute("IsEditable")?.Value.Should().Be("True");
        comboBox.Attribute("ItemsSource")?.Value.Should().Contain("ComposerLookupValues");
        comboBox.Attribute("DisplayMemberPath")?.Value.Should().Be("ListValue");
        comboBox.Attributes().Single(attribute => attribute.Name.LocalName == "TextSearch.TextPath")
            .Value.Should().Be("DisplayValue");
        comboBox.Attribute("Text")?.Value.Should().Contain("SelectedTrack.FiledUnder");
    }

    [Fact]
    public void Editor_performed_by_field_has_keyword_selector()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));

        var textBox = document.Descendants(PresentationNamespace + "TextBox")
            .Single(element => HasAutomationId(element, "PerformedByBox"));

        textBox.Attribute("AcceptsReturn")?.Value.Should().Be("True");
        textBox.Attribute("PreviewKeyDown")?.Value.Should().Be("OnPerformedByPreviewKeyDown");
        textBox.Attribute("KeyDown")?.Value.Should().Be("OnPerformedByKeyDown");
        var source = File.ReadAllText(FindRepositoryFile("EditorWindow.xaml.cs"));
        source.Should().Contain("Key.Enter or Key.Return");
        source.Should().Contain("Key.ImeProcessed");
        document.Descendants(PresentationNamespace + "Button")
            .Single(element => HasAutomationId(element, "PerformedByKeywordsButton"))
            .Attribute("Click")?.Value.Should().Be("OnPerformedByKeywordsClick");
    }

    [Fact]
    public void Editor_fields_have_expected_tab_order()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var expectedOrder = new[]
        {
            "DiscTitleBox",
            "DiscIndexBox",
            "TrackGenreBox",
            "ComposerBox",
            "TrackTitleBox",
            "OpusBox",
            "ConductorBox",
            "OrchestraBox",
            "PerformedByBox",
            "TrackNotesBox",
            "DiscNotesBox",
            "DiscLabelBox",
            "SoundQualityBox",
            "FiledUnderBox"
        };

        var actualOrder = document
            .Descendants()
            .Where(element => element.Attribute("TabIndex") is not null)
            .OrderBy(element => int.Parse(element.Attribute("TabIndex")!.Value))
            .Select(GetAutomationId)
            .ToArray();

        actualOrder.Should().Equal(expectedOrder);
    }

    [Fact]
    public void Editor_defines_keyboard_shortcuts_for_toolbar_actions()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var keyBindings = document
            .Descendants(PresentationNamespace + "KeyBinding")
            .ToArray();

        KeyBindingCommand(keyBindings, "N", "Control").Should().Contain("NewMusicCommand");
        KeyBindingCommand(keyBindings, "D", "Control").Should().Contain("NewDiscCommand");
        KeyBindingCommand(keyBindings, "E", "Control").Should().Contain("EditDiscCommand");
    }

    [Fact]
    public void Editor_places_label_sound_quality_and_filed_under_in_that_visual_order()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var rightSideFieldIds = document
            .Descendants(PresentationNamespace + "ComboBox")
            .Where(element => HasAutomationId(element, "DiscLabelBox")
                || HasAutomationId(element, "SoundQualityBox")
                || HasAutomationId(element, "FiledUnderBox"))
            .OrderBy(element => int.Parse(element.Attribute("Grid.Row")!.Value))
            .Select(GetAutomationId)
            .ToArray();

        rightSideFieldIds.Should().Equal("DiscLabelBox", "SoundQualityBox", "FiledUnderBox");
    }

    [Fact]
    public void Main_window_opens_editor_as_independent_window()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));

        source.Should().Contain("new EditorWindow(viewModel.Editor, viewModel.ConfirmEditorExternalCloseAsync)");
        source.Should().NotContain("Owner = this");
        source.Should().Contain("CenterEditorWindowOverMainWindow");
        source.Should().Contain("editorWindow.Activate();");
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
        return textBoxes.Single(element => HasAutomationId(element, automationId));
    }

    private static bool HasAutomationId(XElement element, string automationId)
    {
        return element.Attributes().Any(attribute =>
            (attribute.Name.LocalName is "AutomationId" or "AutomationProperties.AutomationId" or "Name")
            && attribute.Value == automationId);
    }

    private static string GetAutomationId(XElement element)
    {
        return element.Attributes()
            .Single(attribute => attribute.Name.LocalName is "AutomationId" or "AutomationProperties.AutomationId")
            .Value;
    }

    private static string KeyBindingCommand(
        IEnumerable<XElement> keyBindings,
        string key,
        string modifiers)
    {
        return keyBindings
            .Single(element => element.Attribute("Key")?.Value == key
                && element.Attribute("Modifiers")?.Value == modifiers)
            .Attribute("Command")!
            .Value;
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
