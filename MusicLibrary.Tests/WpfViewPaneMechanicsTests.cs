using System.Xml.Linq;
using System.Runtime.CompilerServices;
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
    public void Navigation_separator_is_visual_only()
    {
        var document = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        var treeViewItemStyle = document
            .Descendants(PresentationNamespace + "Style")
            .Single(element => element.Attribute("TargetType")?.Value == "TreeViewItem");
        var separatorTrigger = treeViewItemStyle
            .Descendants(PresentationNamespace + "DataTrigger")
            .Single(trigger => trigger.Attribute("Binding")?.Value.Contains("IsSeparator") == true);
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));

        separatorTrigger.Descendants(PresentationNamespace + "Setter")
            .Single(setter => setter.Attribute("Property")?.Value == "IsEnabled")
            .Attribute("Value")?.Value.Should().Be("False");
        separatorTrigger.Descendants(PresentationNamespace + "Setter")
            .Single(setter => setter.Attribute("Property")?.Value == "IsHitTestVisible")
            .Attribute("Value")?.Value.Should().Be("False");
        source.Should().Contain("item.DataContext is not LibraryNavigationItem { IsSeparator: true }");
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
        var mainWindowSource = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        var managerSource = File.ReadAllText(FindRepositoryFile("LibraryRowsGridViewManager.cs"));

        mainWindowSource.Should().Contain("libraryRowsGridViewManager.HandleNavigationKey(e)");
        managerSource.Should().Contain("case Key.Up:");
        managerSource.Should().Contain("case Key.Down:");
        managerSource.Should().Contain("case Key.PageUp:");
        managerSource.Should().Contain("case Key.PageDown:");
        managerSource.Should().Contain("case Key.Home:");
        managerSource.Should().Contain("case Key.End:");
        managerSource.Should().Contain("case Key.Left:");
        managerSource.Should().Contain("case Key.Right:");
        managerSource.Should().Contain("if (key == Key.Home)");
        managerSource.Should().Contain("if (key == Key.End)");
        managerSource.Should().Contain("scrollViewer.ScrollToLeftEnd();");
        managerSource.Should().Contain("ScrollHorizontally(scrollViewer, -1);");
        managerSource.Should().Contain("ScrollHorizontally(scrollViewer, 1);");
    }

    [Fact]
    public void View_pane_vertical_keyboard_navigation_preserves_group_context()
    {
        var managerSource = File.ReadAllText(FindRepositoryFile("LibraryRowsGridViewManager.cs"));
        var normalizedManagerSource = managerSource.Replace("\r\n", "\n", StringComparison.Ordinal);

        managerSource.Should().Contain("case Key.Up:");
        managerSource.Should().Contain("SelectAdjacentRow(-1, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);");
        managerSource.Should().Contain("case Key.Down:");
        managerSource.Should().Contain("SelectAdjacentRow(1, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext);");
        managerSource.Should().Contain("case Key.PageUp:");
        managerSource.Should().Contain("case Key.PageDown:");
        managerSource.Should().Contain("TryEnsureGroupedRowHeaderContext(scrollViewer, row)");
        managerSource.Should().Contain("PositionRow(row, rowPosition, selectAfterPosition: true);");
        normalizedManagerSource.Should().NotContain(
            "libraryRowsGrid.SelectedIndex = nextIndex;\n\n        if (libraryRowsGrid.Items[nextIndex] is LibraryViewRow row)");
        managerSource.Should().Contain("DispatcherPriority.Render");
        normalizedManagerSource.Should().NotContain(
            "CompleteGroupedContextPosition(row, scrollViewer, generation),\n            DispatcherPriority.ContextIdle");
    }

    [Fact]
    public void View_pane_restore_after_editor_close_preserves_group_context()
    {
        var managerSource = File.ReadAllText(FindRepositoryFile("LibraryRowsGridViewManager.cs"));
        var normalizedManagerSource = managerSource.Replace("\r\n", "\n", StringComparison.Ordinal);

        normalizedManagerSource.Should().Contain(
            "PositionRow(row, LibraryRowsGridRowPosition.EnsureVisibleWithGroupContext, selectAfterPosition: false);");
        managerSource.Should().Contain("GetGroupedContextAnchor(row)");
        managerSource.Should().Contain("HasSameGrouping(previousRow, row)");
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
        comboBox.Attribute("IsEnabled")?.Value.Should().Contain("IsDiscEditable");
        comboBox.Attribute("ItemsSource")?.Value.Should().Contain("ComposerLookupValues");
        comboBox.Attribute("DisplayMemberPath")?.Value.Should().Be("ListValue");
        comboBox.Attributes().Single(attribute => attribute.Name.LocalName == "TextSearch.TextPath")
            .Value.Should().Be("DisplayValue");
        comboBox.Attribute("Text")?.Value.Should().Contain("SelectedDisc.FiledUnder");
    }

    [Fact]
    public void Editor_enabled_combo_boxes_use_white_field_background()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var comboBoxStyle = document
            .Descendants(PresentationNamespace + "Style")
            .Single(element => element.Attribute("TargetType")?.Value == "ComboBox");
        var fieldComboBoxTemplate = document
            .Descendants(PresentationNamespace + "ControlTemplate")
            .Single(element => element.Attribute(XamlNamespace + "Key")?.Value == "FieldComboBoxTemplate");
        var editableTextBox = fieldComboBoxTemplate
            .Descendants(PresentationNamespace + "TextBox")
            .Single(element => element.Attributes().Any(attribute =>
                attribute.Name.LocalName == "Name" && attribute.Value == "PART_EditableTextBox"));

        comboBoxStyle
            .Descendants(PresentationNamespace + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "Background")
            .Attribute("Value")?.Value.Should().Be("White");
        comboBoxStyle
            .Descendants(PresentationNamespace + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "Template")
            .Attribute("Value")?.Value.Should().Contain("FieldComboBoxTemplate");
        comboBoxStyle
            .Descendants(PresentationNamespace + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "MinHeight")
            .Attribute("Value")?.Value.Should().Be("24");
        fieldComboBoxTemplate
            .Element(PresentationNamespace + "Grid")!
            .Elements(PresentationNamespace + "Border")
            .Single(element => element.Attribute("Grid.ColumnSpan")?.Value == "2")
            .Attribute("Background")?.Value.Should().Contain("TemplateBinding Background");
        editableTextBox.Attribute("Grid.Column")?.Value.Should().Be("0");
        editableTextBox.Attribute("Background")?.Value.Should().Be("Transparent");
        editableTextBox.Attribute("Margin")?.Value.Should().Be("5,0,2,0");
        fieldComboBoxTemplate.Descendants(PresentationNamespace + "ToggleButton")
            .Single(element => element.Attribute(XamlNamespace + "Name")?.Value == "ToggleButton")
            .Attribute("Grid.Column")?.Value.Should().Be("1");
    }

    [Fact]
    public void Editor_disabled_combo_boxes_hide_dropdown_buttons()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var fieldComboBoxTemplate = document
            .Descendants(PresentationNamespace + "ControlTemplate")
            .Single(element => element.Attribute(XamlNamespace + "Key")?.Value == "FieldComboBoxTemplate");
        var disabledTrigger = fieldComboBoxTemplate
            .Descendants(PresentationNamespace + "Trigger")
            .Single(trigger => trigger.Attribute("Property")?.Value == "IsEnabled"
                && trigger.Attribute("Value")?.Value == "False");
        var setters = disabledTrigger.Descendants(PresentationNamespace + "Setter").ToArray();

        setters.Any(setter =>
            setter.Attribute("TargetName")?.Value == "ToggleButton"
            && setter.Attribute("Property")?.Value == "Visibility"
            && setter.Attribute("Value")?.Value == "Collapsed").Should().BeTrue();
        setters.Any(setter =>
            setter.Attribute("TargetName")?.Value == "FieldClickButton"
            && setter.Attribute("Property")?.Value == "Visibility"
            && setter.Attribute("Value")?.Value == "Collapsed").Should().BeTrue();
        setters.Any(setter =>
            setter.Attribute("TargetName")?.Value == "PART_EditableTextBox"
            && setter.Attribute("Property")?.Value == "Grid.ColumnSpan"
            && setter.Attribute("Value")?.Value == "2").Should().BeTrue();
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
    public void Editor_track_title_and_performed_by_select_all_when_keyboard_focus_enters()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var textBoxes = document.Descendants(PresentationNamespace + "TextBox").ToArray();

        FindTextBox(textBoxes, "TrackTitleBox").Attribute("GotKeyboardFocus")?.Value
            .Should().Be("OnSelectAllTextBoxGotKeyboardFocus");
        FindTextBox(textBoxes, "PerformedByBox").Attribute("GotKeyboardFocus")?.Value
            .Should().Be("OnSelectAllTextBoxGotKeyboardFocus");
    }

    [Fact]
    public void Editor_has_bottom_status_line_for_mode_feedback()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var statusText = document.Descendants(PresentationNamespace + "TextBlock")
            .Single(element => HasAutomationId(element, "EditorStatusText"));
        var statusStyle = document.Descendants(PresentationNamespace + "Style")
            .Single(element => element.Attribute(XamlNamespace + "Key")?.Value == "EditorStatusText");

        statusText.Attribute("Text")?.Value.Should().Contain("EditorStatusText");
        statusText.Ancestors(PresentationNamespace + "Border").First()
            .Attribute("DockPanel.Dock")?.Value.Should().Be("Bottom");
        statusStyle.Descendants(PresentationNamespace + "DataTrigger")
            .Single()
            .Attribute("Binding")?.Value.Should().Contain("IsEditorStatusWarning");
    }

    [Fact]
    public void Editor_fields_have_expected_tab_order()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var expectedOrder = new[]
        {
            "DiscTitleBox",
            "DiscIndexBox",
            "MediaBox",
            "FiledUnderBox",
            "DiscLabelBox",
            "SoundQualityBox",
            "FileFormatBox",
            "FileSampleRateBox",
            "FileBitDepthBox",
            "FileCodecBox",
            "FileBitRateBox",
            "TrackGenreBox",
            "ComposerBox",
            "TrackTitleBox",
            "OpusBox",
            "ConductorBox",
            "OrchestraBox",
            "PerformedByBox",
            "TrackNotesBox",
            "DiscNotesBox"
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
    public void Editor_escape_key_requests_normal_window_close()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var window = document.Descendants(PresentationNamespace + "Window").Single();
        var source = File.ReadAllText(FindRepositoryFile("EditorWindow.xaml.cs"));

        window.Attribute("PreviewKeyDown")?.Value.Should().Be("OnEditorPreviewKeyDown");
        source.Should().Contain("IsEscapeKey(e)");
        source.Should().Contain("IsComboBoxDropDownOpen");
        source.Should().Contain("Close();");
    }

    [Fact]
    public void Editor_places_disc_metadata_in_expected_tab_order()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var discMetadataFieldIds = document
            .Descendants()
            .Where(element => HasAutomationId(element, "DiscLabelBox")
                || HasAutomationId(element, "SoundQualityBox")
                || HasAutomationId(element, "FiledUnderBox"))
            .OrderBy(element => int.Parse(element.Attribute("TabIndex")!.Value))
            .Select(GetAutomationId)
            .ToArray();

        discMetadataFieldIds.Should().Equal("FiledUnderBox", "DiscLabelBox", "SoundQualityBox");
    }

    [Fact]
    public void Editor_places_media_with_filed_under_disc_metadata()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var filedUnderSection = SectionBorderForAutomationId(document, "FiledUnderBox");
        var discHeaderSection = SectionBorderForAutomationId(document, "DiscTitleBox");
        var mediaField = document.Descendants(PresentationNamespace + "ComboBox")
            .Single(element => HasAutomationId(element, "MediaBox"));

        SectionBorderForAutomationId(document, "MediaBox").Should().BeSameAs(filedUnderSection);
        mediaField.Attribute("ItemsSource")?.Value.Should().Contain("DiscMediaValues");
        mediaField.Attribute("SelectedItem")?.Value.Should().Contain("SelectedDisc.Media");
        mediaField.Attribute("IsEnabled")?.Value.Should().Contain("IsDiscEditable");
        filedUnderSection.Descendants(PresentationNamespace + "TextBlock")
            .Select(element => element.Attribute("Text")?.Value)
            .Should().Contain(new[] { "Media", "Filed under" });
        discHeaderSection.Descendants(PresentationNamespace + "TextBlock")
            .Select(element => element.Attribute("Text")?.Value)
            .Should().NotContain("Media");
    }

    [Fact]
    public void Editor_has_collapsible_file_audio_metadata_section()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var fileSection = SectionBorderForAutomationId(document, "FileFormatBox");

        fileSection.Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.IsFileMedia");
        fileSection.Descendants(PresentationNamespace + "ComboBox")
            .Select(GetAutomationId)
            .Should().Equal(
                "FileFormatBox",
                "FileSampleRateBox",
                "FileBitDepthBox",
                "FileCodecBox",
                "FileBitRateBox");
        ElementForAutomationId(document, "FileBitDepthBox")
            .Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.IsLosslessFile");
        ElementForAutomationId(document, "FileCodecBox")
            .Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.IsLossyFile");
        ElementForAutomationId(document, "FileBitRateBox")
            .Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.IsLossyFile");
    }

    [Fact]
    public void Editor_reserves_action_column_for_dropdown_aligned_field_rows()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var actionColumnWidth = document.Descendants(PresentationNamespace + "GridLength")
            .Single(element => element.Attribute(XamlNamespace + "Key")?.Value == "FieldActionColumnWidth");
        var actionGapWidth = document.Descendants(PresentationNamespace + "GridLength")
            .Single(element => element.Attribute(XamlNamespace + "Key")?.Value == "FieldActionGapWidth");

        actionColumnWidth.Value.Should().Be("22");
        actionGapWidth.Value.Should().Be("4");
        FieldGridColumnWidth(document, "FiledUnderBox", 2).Should().Contain("FieldActionColumnWidth");
        FieldGridColumnWidth(document, "MediaBox", 2).Should().Contain("FieldActionColumnWidth");
        FieldGridColumnWidth(document, "FileFormatBox", 2).Should().Contain("FieldActionColumnWidth");
        FieldGridColumnWidth(document, "ComposerBox", 2).Should().Contain("FieldActionColumnWidth");
        FieldGridColumnWidth(document, "PerformedByBox", 2).Should().Contain("FieldActionGapWidth");
        FieldGridColumnWidth(document, "PerformedByBox", 3).Should().Contain("FieldActionColumnWidth");
        ElementForAutomationId(document, "FiledUnderBox").Attribute("Grid.ColumnSpan")?.Value.Should().Be("2");
        ElementForAutomationId(document, "ComposerBox").Attribute("Grid.ColumnSpan")?.Value.Should().Be("2");
        ElementForAutomationId(document, "ConductorBox").Attribute("Grid.ColumnSpan")?.Value.Should().Be("3");
        ElementForAutomationId(document, "PerformedByKeywordsButton")
            .Attribute("Grid.Column")?.Value.Should().Be("3");
        ElementForAutomationId(document, "PerformedByKeywordsButton")
            .Attribute("MinHeight")?.Value.Should().Be("24");
    }

    [Fact]
    public void Editor_places_music_and_disc_notes_together_in_that_order()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var notesPanel = FindTextBox(
                document.Descendants(PresentationNamespace + "TextBox"),
                "TrackNotesBox")
            .Parent;

        notesPanel.Should().NotBeNull();
        notesPanel!.Name.LocalName.Should().Be("StackPanel");
        notesPanel.Elements(PresentationNamespace + "TextBox")
            .Select(GetAutomationId)
            .Should().Equal("TrackNotesBox", "DiscNotesBox");
    }

    [Fact]
    public void Editor_keeps_single_row_sections_from_stretching_to_neighbor_height()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));

        SectionBorderForAutomationId(document, "FiledUnderBox")
            .Attribute("VerticalAlignment")?.Value.Should().Be("Top");
        SectionBorderForAutomationId(document, "TrackGenreBox")
            .Attribute("VerticalAlignment")?.Value.Should().Be("Top");
    }

    [Fact]
    public void Editor_places_genre_on_its_own_track_row()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var genreSection = SectionBorderForAutomationId(document, "TrackGenreBox");

        genreSection.Attribute("Grid.Row")?.Value.Should().Be("4");
        genreSection.Attribute("Grid.Column")?.Value.Should().Be("0");
        var sectionAtRightOfGenreRow = document.Descendants(PresentationNamespace + "Border")
            .Where(element => element.Attribute("Style")?.Value.Contains("SectionBorder", StringComparison.Ordinal) == true)
            .Where(element => element.Attribute("Grid.Row")?.Value == "4")
            .Where(element => element.Attribute("Grid.Column")?.Value == "2")
            .ToArray();

        sectionAtRightOfGenreRow.Should().BeEmpty();
    }

    [Fact]
    public void Editor_combines_performance_fields_aligned_with_track_title_fields()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var trackTitleSection = SectionBorderForAutomationId(document, "ComposerBox");
        var performanceSection = SectionBorderForAutomationId(document, "ConductorBox");
        var performanceGrid = performanceSection
            .Elements(PresentationNamespace + "Grid")
            .Single();

        trackTitleSection.Attribute("Grid.Row")?.Value.Should().Be("5");
        trackTitleSection.Attribute("Grid.Column")?.Value.Should().Be("0");
        performanceSection.Attribute("Grid.Row")?.Value.Should().Be("5");
        performanceSection.Attribute("Grid.Column")?.Value.Should().Be("2");
        SectionBorderForAutomationId(document, "OrchestraBox").Should().BeSameAs(performanceSection);
        SectionBorderForAutomationId(document, "PerformedByBox").Should().BeSameAs(performanceSection);
        performanceGrid.Element(PresentationNamespace + "Grid.RowDefinitions")!
            .Elements(PresentationNamespace + "RowDefinition")
            .Select(row => row.Attribute("Height")?.Value ?? "Auto")
            .Should().Equal("Auto", "Auto", "Auto");
        FindTextBox(document.Descendants(PresentationNamespace + "TextBox"), "PerformedByBox")
            .Attribute("Grid.Row")?.Value.Should().Be("2");
    }

    [Fact]
    public void Editor_uses_lightweight_disc_track_divider()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var divider = document.Descendants(PresentationNamespace + "Border")
            .Single(element => element.Attribute("Grid.ColumnSpan")?.Value == "3"
                && element.Attribute("Background")?.Value == "Black"
                && element.Attribute("Grid.Row")?.Value == "3");

        divider.Attribute("Height")?.Value.Should().Be("0.5");
    }

    [Fact]
    public void Editor_uses_consistent_section_air()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var sectionBorderStyle = document.Descendants(PresentationNamespace + "Style")
            .Single(element => element.Attribute(XamlNamespace + "Key")?.Value == "SectionBorder");

        sectionBorderStyle.Descendants(PresentationNamespace + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "Margin")
            .Attribute("Value")?.Value.Should().Be("0,0,0,16");
        sectionBorderStyle.Descendants(PresentationNamespace + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "Padding")
            .Attribute("Value")?.Value.Should().Be("8");
        sectionBorderStyle.Descendants(PresentationNamespace + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "BorderBrush")
            .Attribute("Value")?.Value.Should().Be("#6B7280");
        SectionBorderForAutomationId(document, "DiscTitleBox")
            .Attribute("Margin")?.Value.Should().Be("0,0,0,16");
    }

    [Fact]
    public void Main_window_opens_editor_as_independent_window()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));

        source.Should().Contain("new EditorWindow(viewModel.Editor, viewModel.ConfirmEditorWindowCloseAsync)");
        source.Should().NotContain("Owner = this");
        source.Should().Contain("CenterEditorWindowOverMainWindow");
        source.Should().Contain("editorWindow.Activate();");
    }

    [Fact]
    public void Main_window_saves_editor_bounds_when_editor_starts_closing()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));

        source.Should().Contain("editorWindow.Closing += OnEditorWindowClosing;");
        source.Should().Contain("private void OnEditorWindowClosing(object? sender, CancelEventArgs e)");
        source.Should().Contain("if (!e.Cancel && sender is EditorWindow window)");
        source.Should().Contain("SaveEditorWindowBounds(window);");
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

    private static XElement SectionBorderForAutomationId(XDocument document, string automationId)
    {
        var element = ElementForAutomationId(document, automationId);

        return element.Ancestors(PresentationNamespace + "Border")
            .First(border => border.Attribute("Style")?.Value.Contains("SectionBorder", StringComparison.Ordinal) == true);
    }

    private static XElement ElementForAutomationId(XDocument document, string automationId)
    {
        return document.Descendants()
            .Single(candidate => HasAutomationId(candidate, automationId));
    }

    private static string FieldGridColumnWidth(XDocument document, string automationId, int columnIndex)
    {
        return ElementForAutomationId(document, automationId)
            .Ancestors(PresentationNamespace + "Grid")
            .First()
            .Element(PresentationNamespace + "Grid.ColumnDefinitions")!
            .Elements(PresentationNamespace + "ColumnDefinition")
            .ElementAt(columnIndex)
            .Attribute("Width")!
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

    private static string FindRepositoryFile(
        string fileName,
        [CallerFilePath] string sourceFilePath = "")
    {
        foreach (var startDirectory in new[]
                 {
                     Path.GetDirectoryName(sourceFilePath) ?? string.Empty,
                     Environment.CurrentDirectory,
                     AppContext.BaseDirectory
                 }.Where(directory => !string.IsNullOrWhiteSpace(directory)).Distinct())
        {
            var directory = new DirectoryInfo(startDirectory);

            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, fileName);

                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }
        }

        throw new FileNotFoundException($"Could not find {fileName} from {AppContext.BaseDirectory}.");
    }
}
