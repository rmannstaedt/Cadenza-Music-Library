using System.Xml.Linq;
using System.Runtime.CompilerServices;
using FluentAssertions;

namespace MusicLibrary.Tests;

public sealed class WpfViewPaneMechanicsTests
{
    private static readonly XNamespace PresentationNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void Database_setup_defaults_to_encrypted_trusted_connections()
    {
        var document = XDocument.Load(FindRepositoryFile("DatabaseSetupWindow.xaml"));
        var encryptCheckBox = ElementForName(document, "EncryptCheckBox");
        var trustCheckBox = ElementForName(document, "TrustServerCertificateCheckBox");
        var codeBehind = File.ReadAllText(FindRepositoryFile("DatabaseSetupWindow.xaml.cs"));

        encryptCheckBox.Attribute("IsChecked")?.Value.Should().Be("True");
        trustCheckBox.Attribute("IsChecked")?.Value.Should().Be("True");
        codeBehind.Should().Contain("ReadBoolean(builder, \"Encrypt\", true)");
        codeBehind.Should().Contain("ReadBoolean(builder, \"TrustServerCertificate\", true)");
    }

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

    [Theory]
    [InlineData(101, 101, 13)]
    [InlineData(499, 101, 14)]
    [InlineData(101, 399, 16)]
    [InlineData(499, 399, 17)]
    [InlineData(101, 250, 10)]
    [InlineData(499, 250, 11)]
    [InlineData(300, 101, 12)]
    [InlineData(300, 399, 15)]
    [InlineData(300, 250, 0)]
    public void Resize_hit_target_maps_edges_and_corners_to_native_results(
        int pointerX,
        int pointerY,
        int expectedHitTest)
    {
        WindowResizeHitTarget.ResolveHitTest(
                100,
                100,
                500,
                400,
                pointerX,
                pointerY,
                8,
                8)
            .Should().Be(expectedHitTest);
    }

    [Fact]
    public void Standard_resizable_windows_attach_the_shared_native_resize_hit_target()
    {
        foreach (var fileName in new[]
                 {
                     "MainWindow.xaml.cs",
                     "EditorWindow.xaml.cs",
                     "DatabaseSetupWindow.xaml.cs",
                     "QuickReferenceWindow.xaml.cs",
                     "PerformerKeywordWindow.xaml.cs",
                     "ManagedNotesPreviewWindow.xaml.cs",
                     "FolderTransformationPreviewWindow.xaml.cs"
                 })
        {
            File.ReadAllText(FindRepositoryFile(fileName))
                .Should().Contain("WindowResizeHitTarget.Attach(this);");
        }

        File.ReadAllText(FindRepositoryFile("DetachedFolderTreeWindow.xaml.cs"))
            .Should().NotContain("WindowResizeHitTarget.Attach(this);");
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
        var navigationTemplate = document
            .Descendants(PresentationNamespace + "HierarchicalDataTemplate")
            .Single();
        var treeViewItemStyle = document
            .Descendants(PresentationNamespace + "Style")
            .Single(element => element.Attribute("TargetType")?.Value == "TreeViewItem");
        var separatorTrigger = treeViewItemStyle
            .Descendants(PresentationNamespace + "DataTrigger")
            .Single(trigger => trigger.Attribute("Binding")?.Value.Contains("IsSeparator") == true);

        separatorTrigger.Descendants(PresentationNamespace + "Setter")
            .Single(setter => setter.Attribute("Property")?.Value == "IsEnabled")
            .Attribute("Value")?.Value.Should().Be("False");
        separatorTrigger.Descendants(PresentationNamespace + "Setter")
            .Single(setter => setter.Attribute("Property")?.Value == "IsHitTestVisible")
            .Attribute("Value")?.Value.Should().Be("False");
        navigationTemplate.Descendants()
            .Any(element => element.Attribute(XamlNamespace + "Name")?.Value == "NavigationSectionDivider")
            .Should().BeTrue();
        navigationTemplate.Descendants(PresentationNamespace + "TextBlock")
            .Any(element => element.Attribute(XamlNamespace + "Name")?.Value == "NavigationSectionDividerIcon")
            .Should().BeTrue();
    }

    [Fact]
    public void Navigation_tree_has_top_spacing_below_heading()
    {
        var document = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        var treeView = document
            .Descendants(PresentationNamespace + "TreeView")
            .Single(element => HasAutomationId(element, "NavigationTree"));

        treeView.Attribute("Padding")?.Value.Should().Be("4,6,4,0");
    }

    [Fact]
    public void Navigation_expander_click_is_excluded_before_full_row_selection()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        var handler = ExtractMethodSource(
            source,
            "private void OnNavigationTreePreviewMouseLeftButtonDown",
            "private void OnWindowPreviewKeyDown");
        var expanderGuard = ExtractMethodSource(
            source,
            "private static bool IsNavigationTreeExpanderHit",
            "private static TreeViewItem? FindTreeViewItemAtRowPosition");

        handler.Should().Contain("IsNavigationTreeExpanderHit(");
        handler.IndexOf("IsNavigationTreeExpanderHit(", StringComparison.Ordinal)
            .Should().BeLessThan(handler.IndexOf("treeViewItem.IsSelected = true", StringComparison.Ordinal));
        handler.Should().Contain("ToggleNavigationCategoryExpansion(navigationItem)");
        handler.Should().Contain("e.Handled = true");
        expanderGuard.Should().Contain("if (!item.HasItems)");
        expanderGuard.Should().Contain("FindAncestor<ToggleButton>(originalSource)");
        expanderGuard.Should().Contain(".TransformToAncestor(treeView)");
        expanderGuard.Should().Contain("position.X >= itemLeft && position.X < itemLeft + 20");
        expanderGuard.Should().Contain("item.Template.FindName(\"Expander\", item)");
        expanderGuard.Should().Contain("bounds.Contains(position)");
    }

    [Fact]
    public void View_pane_enables_header_sorting_but_not_column_visibility_or_order_changes()
    {
        var dataGrid = LoadLibraryRowsGrid();

        dataGrid.Attribute("CanUserSortColumns")?.Value.Should().Be("True");
        dataGrid.Attribute("AutoGenerateColumns")?.Value.Should().Be("False");
        dataGrid.Attribute("CanUserReorderColumns")?.Value.Should().Be("False");
        dataGrid.Descendants(PresentationNamespace + "ContextMenu").Should().BeEmpty();
    }

    [Fact]
    public void Editor_text_boxes_apply_practical_input_length_limits()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var textBoxes = document.Descendants(PresentationNamespace + "TextBox").ToArray();

        FindTextBox(textBoxes, "DiscTitleBox").Attribute("MaxLength")?.Value.Should().Be("256");
        var discIndexBox = FindTextBox(textBoxes, "DiscIndexBox");
        discIndexBox.Attribute("MaxLength")?.Value.Should().Be("5");
        discIndexBox.Attribute("Width")?.Value.Should().Be("64");
        discIndexBox.Attribute("HorizontalAlignment")?.Value.Should().Be("Left");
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
        comboBox.Attribute("IsTextSearchEnabled")?.Value.Should().Be("False");
        comboBox.Attribute("IsEnabled")?.Value.Should().Contain("IsDiscEditable");
        comboBox.Attribute("ItemsSource")?.Value.Should().Contain("FiledUnderSuggestions");
        comboBox.Attribute("DisplayMemberPath")?.Value.Should().Be("ListValue");
        comboBox.Attributes().Single(attribute => attribute.Name.LocalName == "TextSearch.TextPath")
            .Value.Should().Be("DisplayValue");
        comboBox.Attribute("Text")?.Value.Should().Contain("SelectedDisc.FiledUnder");
    }

    [Fact]
    public void Every_editable_editor_dropdown_uses_free_form_filtered_suggestions()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var expectedSuggestionSources = new Dictionary<string, string>
        {
            ["FiledUnderBox"] = "FiledUnderSuggestions",
            ["DiscLabelBox"] = "LabelSuggestions",
            ["SoundQualityBox"] = "SoundQualitySuggestions",
            ["FileSampleRateBox"] = "FileSampleRateSuggestions",
            ["FileBitDepthBox"] = "FileBitDepthSuggestions",
            ["FileCodecBox"] = "FileCodecSuggestions",
            ["FileBitRateBox"] = "FileBitRateSuggestions",
            ["ComposerBox"] = "ComposerSuggestions",
            ["ConductorBox"] = "ConductorSuggestions",
            ["OrchestraBox"] = "OrchestraSuggestions"
        };
        var editableComboBoxes = document
            .Descendants(PresentationNamespace + "ComboBox")
            .Where(element => element.Attribute("IsEditable")?.Value == "True")
            .ToArray();

        editableComboBoxes.Select(GetAutomationId)
            .Should().BeEquivalentTo(expectedSuggestionSources.Keys);

        foreach (var comboBox in editableComboBoxes)
        {
            var automationId = GetAutomationId(comboBox);
            comboBox.Attribute("IsTextSearchEnabled")?.Value.Should().Be("False");
            comboBox.Attribute("ItemsSource")?.Value.Should().Contain(expectedSuggestionSources[automationId]);
            comboBox.Attribute("TextBoxBase.TextChanged")?.Value.Should().Be("OnEditableLookupTextChanged");
            comboBox.Attribute("SelectionChanged")?.Value.Should().Be("OnEditableLookupSelectionChanged");
            comboBox.Attribute("PreviewKeyDown")?.Value.Should().Be("OnEditableLookupPreviewKeyDown");
            comboBox.Attribute("LostKeyboardFocus")?.Value.Should().Be("OnEditableLookupLostKeyboardFocus");
        }
    }

    [Fact]
    public void Editor_opens_suggestions_before_restoring_the_typed_text_caret()
    {
        var codeBehind = File.ReadAllText(FindRepositoryFile("EditorWindow.xaml.cs"));
        var openDropdown = codeBehind.IndexOf("comboBox.IsDropDownOpen = shouldOpen;", StringComparison.Ordinal);
        var preserveCaret = codeBehind.IndexOf(
            "PreserveEditableLookupText(comboBox, textBox, typedText, caretIndex);",
            StringComparison.Ordinal);

        openDropdown.Should().BeGreaterThan(-1);
        preserveCaret.Should().BeGreaterThan(openDropdown);
        codeBehind.Should().Contain("textBox.Select(Math.Min(caretIndex, typedText.Length), 0);");
        codeBehind.Should().Contain("CollapseEditableLookupSelection(comboBox, textBox, typedText, caretIndex)");
        codeBehind.Should().Contain("DispatcherPriority.Input");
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
        document.Descendants(PresentationNamespace + "Button")
            .Single(element => HasAutomationId(element, "PerformedByKeywordsButton"))
            .Attribute("Click")?.Value.Should().Be("OnPerformedByKeywordsClick");
    }

    [Fact]
    public void Editor_replaceable_track_text_selects_all_when_keyboard_focus_enters()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var textBoxes = document.Descendants(PresentationNamespace + "TextBox").ToArray();

        FindTextBox(textBoxes, "TrackTitleBox").Attribute("GotKeyboardFocus")?.Value
            .Should().Be("OnSelectAllTextBoxGotKeyboardFocus");
        FindTextBox(textBoxes, "OpusBox").Attribute("GotKeyboardFocus")?.Value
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
    public void Editor_toolbar_groups_dangerous_actions_between_editing_and_confirmation_actions()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var primaryGroup = ElementForName(document, "EditorPrimaryToolbarGroup");
        var dangerGroup = ElementForName(document, "EditorDangerToolbarGroup");
        var confirmationGroup = ElementForName(document, "EditorConfirmationToolbarGroup");

        primaryGroup.Descendants(PresentationNamespace + "Button")
            .Select(GetAutomationId)
            .Should().Equal(
                "EditorNewDiscButton",
                "EditorNewMusicButton",
                "EditorEditDiscButton",
                "EditorEditDiscIndexButton");
        dangerGroup.Descendants(PresentationNamespace + "Button")
            .Select(GetAutomationId)
            .Should().Equal("EditorDeleteTrackButton");
        document.Descendants(PresentationNamespace + "Button")
            .Should().NotContain(button => GetAutomationId(button) == "EditorDeleteDiscButton");
        primaryGroup.Descendants(PresentationNamespace + "Button")
            .Single(button => GetAutomationId(button) == "EditorEditDiscIndexButton")
            .Attribute("Command")?.Value.Should().Contain("EditDiscIndexCommand");
        confirmationGroup.Descendants(PresentationNamespace + "Button")
            .Select(GetAutomationId)
            .Should().Equal("EditorDoneButton", "EditorCancelButton");

        var confirmationButtons = confirmationGroup.Descendants(PresentationNamespace + "Button").ToArray();
        confirmationButtons.Select(button => button.Attribute("Content")?.Value)
            .Should().Equal("OK", "Close");
        confirmationButtons.Single(button => GetAutomationId(button) == "EditorCancelButton")
            .Attribute("Click")?.Value.Should().Be("OnCloseButtonClick");
        confirmationButtons.Single(button => GetAutomationId(button) == "EditorCancelButton")
            .Attribute("Command").Should().BeNull();
    }

    [Fact]
    public void Editor_disc_header_has_inline_go_to_disc_button_after_disc_index()
    {
        var document = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var inlineButtonStyle = document.Descendants(PresentationNamespace + "Style")
            .Single(element => element.Attribute(XamlNamespace + "Key")?.Value == "InlineSecondaryButton");
        var goToDiscButton = document.Descendants(PresentationNamespace + "Button")
            .Single(element => HasAutomationId(element, "EditorGoToDiscButton"));
        var discIndexText = document.Descendants(PresentationNamespace + "TextBlock")
            .Single(element => element.Attribute("Text")?.Value.Contains("SelectedDisc.DiscIndex") == true);
        var icon = goToDiscButton.Descendants(PresentationNamespace + "TextBlock")
            .Single(element => element.Attribute("FontFamily")?.Value == "Segoe MDL2 Assets");

        goToDiscButton.Attribute("Command")?.Value.Should().Contain("GoToDiscCommand");
        goToDiscButton.Attribute("Grid.Row")?.Value.Should().Be("1");
        goToDiscButton.Attribute("HorizontalAlignment")?.Value.Should().Be("Left");
        goToDiscButton.Attribute("Margin")?.Value.Should().Be("16,4,0,0");
        inlineButtonStyle.Descendants(PresentationNamespace + "Setter")
            .Single(setter => setter.Attribute("Property")?.Value == "MinHeight")
            .Attribute("Value")?.Value.Should().Be("19");
        inlineButtonStyle.Descendants(PresentationNamespace + "Setter")
            .Single(setter => setter.Attribute("Property")?.Value == "Padding")
            .Attribute("Value")?.Value.Should().Be("5,0");
        inlineButtonStyle.Descendants(PresentationNamespace + "Setter")
            .Single(setter => setter.Attribute("Property")?.Value == "Background")
            .Attribute("Value")?.Value.Should().Be("#F8FAFC");
        inlineButtonStyle.Descendants(PresentationNamespace + "Setter")
            .Single(setter => setter.Attribute("Property")?.Value == "BorderBrush")
            .Attribute("Value")?.Value.Should().Be("#CBD5E1");
        discIndexText.Attribute("VerticalAlignment")?.Value.Should().Be("Center");
        discIndexText.Attribute("Margin")?.Value.Should().Be("0,4,0,0");
        icon.Attribute("FontSize")?.Value.Should().Be("9");
        icon.Attribute("VerticalAlignment")?.Value.Should().Be("Center");
        icon.Attribute("Margin")?.Value.Should().Be("0,0,5,0");
        icon.Attribute("Text")?.Value.Should().Be("\uE76C");
        goToDiscButton.Descendants(PresentationNamespace + "TextBlock")
            .Any(element => element.Attribute("Text")?.Value == "go to disc")
            .Should().BeTrue();
    }

    [Fact]
    public void Main_window_defers_go_to_disc_alignment_until_layout_idle()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        var handlerStart = source.IndexOf(
            "private async void OnBrowserSelectedRowAlignedToTopRequested",
            StringComparison.Ordinal);

        handlerStart.Should().BeGreaterThanOrEqualTo(0);
        var handlerEnd = source.IndexOf(
            "private void RestoreWindowBounds",
            handlerStart,
            StringComparison.Ordinal);
        var handler = source[handlerStart..handlerEnd];

        handler.Should().Contain("Dispatcher.InvokeAsync");
        handler.Should().Contain("DispatcherPriority.ContextIdle");
        handler.Should().Contain("SelectLibraryRow(row)");
    }

    [Fact]
    public void Main_window_routes_browsing_navigation_keys_at_window_level()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        var handler = ExtractMethodSource(
            source,
            "private void OnWindowPreviewKeyDown",
            "private void OnSearchBoxPreviewKeyDown");

        handler.Should().Contain("var originalSource = e.OriginalSource as DependencyObject;");
        handler.Should().Contain("IsTextEntryControl(originalSource)");
        handler.Should().Contain("viewModel.IsCatalogViewActive");
        handler.Should().Contain("IsLibraryRowsNavigationKey(e)");
        handler.Should().Contain("HandleLibraryRowsNavigationKey(e)");
        handler.IndexOf("HandleLibraryRowsNavigationKey(e)", StringComparison.Ordinal)
            .Should().BeLessThan(handler.IndexOf("TryGetTypedJumpText", StringComparison.Ordinal));
        handler.IndexOf("HandleLibraryRowsNavigationKey(e)", StringComparison.Ordinal)
            .Should().BeLessThan(handler.IndexOf("Keyboard.Modifiers", StringComparison.Ordinal));
    }

    [Fact]
    public void Main_window_routes_enter_to_selected_row_after_window_level_navigation()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        var handler = ExtractMethodSource(
            source,
            "private void OnWindowPreviewKeyDown",
            "private void OnSearchBoxPreviewKeyDown");
        var commandControlGuard = ExtractMethodSource(
            source,
            "private static bool IsCommandControl",
            "private void OnLibraryRowsGridPreviewMouseLeftButtonUp");

        handler.Should().Contain("e.Key is Key.Enter or Key.Return");
        handler.Should().Contain("!IsCommandControl(originalSource)");
        handler.Should().Contain("ExecuteEditSelectionCommand()");
        handler.IndexOf("ExecuteEditSelectionCommand()", StringComparison.Ordinal)
            .Should().BeLessThan(handler.IndexOf("TryGetTypedJumpText", StringComparison.Ordinal));
        commandControlGuard.Should().Contain("FindAncestor<ButtonBase>(dependencyObject)");
        commandControlGuard.Should().Contain("FindAncestor<MenuItem>(dependencyObject)");
    }

    [Fact]
    public void Main_window_defines_startup_ready_command_shortcuts()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        var handler = ExtractMethodSource(
            source,
            "private void OnWindowPreviewKeyDown",
            "private bool TryHandleMainWindowShortcut");
        var shortcuts = ExtractMethodSource(
            source,
            "private bool TryHandleMainWindowShortcut",
            "private static void ExecuteCommandIfAvailable");

        handler.Should().Contain("TryHandleMainWindowShortcut(e)");
        handler.IndexOf("TryHandleMainWindowShortcut(e)", StringComparison.Ordinal)
            .Should().BeLessThan(handler.IndexOf("IsTextEntryControl(originalSource)", StringComparison.Ordinal));
        shortcuts.Should().Contain("case Key.F:");
        shortcuts.Should().Contain("SearchBox.Focus();");
        shortcuts.Should().Contain("SearchBox.SelectAll();");
        shortcuts.Should().Contain("case Key.D:");
        shortcuts.Should().Contain("viewModel.Editor.StartNewDiscCommand");
        shortcuts.Should().Contain("case Key.T:");
        shortcuts.Should().Contain("viewModel.Editor.StartNewTrackCommand");
        shortcuts.Should().Contain("case Key.E:");
        shortcuts.Should().Contain("viewModel.Editor.EditSelectionCommand");
        shortcuts.Should().Contain("case Key.P:");
        shortcuts.Should().Contain("viewModel.PlayDiscCommand");
        shortcuts.Should().Contain("PlayInMusicPlayerCommand");
        shortcuts.Should().Contain("case Key.L when viewModel.IsCatalogViewActive:");
        shortcuts.Should().Contain("viewModel.ListDiscFilesCommand");
        shortcuts.Should().Contain("case Key.O:");
        shortcuts.Should().Contain("viewModel.OpenDiscFolderCommand");
        shortcuts.Should().Contain("RevealInFileManagerCommand");
        shortcuts.Should().NotContain("case Key.V:");
    }

    [Fact]
    public void Catalog_toolbar_separates_disc_actions_from_creation_and_editing_actions()
    {
        var document = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        var play = ElementForAutomationId(document, "PlayDiscButton");
        var list = ElementForAutomationId(document, "ListDiscFilesButton");
        var open = ElementForAutomationId(document, "OpenDiscFolderButton");
        var newDisc = ElementForAutomationId(document, "StartNewDiscButton");
        var newTrack = ElementForAutomationId(document, "StartNewTrackButton");
        var editor = ElementForAutomationId(document, "EditSelectionButton");
        var editSelection = ElementForAutomationId(document, "EditSelectionMenu");

        new[] { play, list, open }.Select(element => element.Parent).Distinct().Should().ContainSingle();
        new[] { newDisc, newTrack, editor, editSelection }.Select(element => element.Parent).Distinct()
            .Should().ContainSingle();
        play.Parent!.Attribute("Grid.Column")?.Value.Should().Be("0");
        newDisc.Parent!.Attribute("Grid.Column")?.Value.Should().Be("2");
        new[] { play, list, open, newDisc, newTrack, editor, editSelection }
            .Select(element => element.Attribute("Content")?.Value)
            .Should().Equal(
                "Play disc",
                "List files",
                "Open folder",
                "New disc",
                "New track",
                "Editor",
                "Edit selection...");
        play.Attribute("Command")?.Value.Should().Be("{Binding PlayDiscCommand}");
        list.Attribute("Command")?.Value.Should().Be("{Binding ListDiscFilesCommand}");
        open.Attribute("Command")?.Value.Should().Be("{Binding OpenDiscFolderCommand}");
    }

    [Fact]
    public void Every_button_has_an_explanatory_tooltip_and_disabled_buttons_can_show_it()
    {
        var xamlFiles = Directory.GetFiles(FindRepositoryDirectory(), "*.xaml", SearchOption.TopDirectoryOnly);

        foreach (var xamlFile in xamlFiles)
        {
            var document = XDocument.Load(xamlFile);
            var buttonsWithoutTooltips = document.Descendants(PresentationNamespace + "Button")
                .Where(button => string.IsNullOrWhiteSpace(button.Attribute("ToolTip")?.Value)
                    && button.Element(PresentationNamespace + "Button.ToolTip") is null)
                .ToArray();
            buttonsWithoutTooltips.Should().BeEmpty(
                $"every button in {Path.GetFileName(xamlFile)} should explain its action");
        }

        var app = XDocument.Load(FindRepositoryFile("App.xaml"));
        var buttonStyle = app.Descendants(PresentationNamespace + "Style")
            .Single(style => style.Attribute("TargetType")?.Value == "{x:Type Button}");
        var disabledTooltipSetters = buttonStyle.Descendants(PresentationNamespace + "Setter")
            .Where(setter => setter.Attribute("Property")?.Value == "ToolTipService.ShowOnDisabled"
                && setter.Attribute("Value")?.Value == "True")
            .ToArray();
        disabledTooltipSetters.Should().ContainSingle();
    }

    [Fact]
    public void Successful_typed_jump_focuses_view_pane_for_following_enter_key()
    {
        var windowSource = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        var typedJumpHandler = ExtractMethodSource(
            windowSource,
            "private bool TrySelectCategory",
            "private void SelectLibraryRow");
        var managerSource = File.ReadAllText(FindRepositoryFile("LibraryRowsGridViewManager.cs"));
        var jumpPositioning = ExtractMethodSource(
            managerSource,
            "public void SelectAndPositionRowForJump",
            "public void PositionRowWithoutSelectionChange");

        typedJumpHandler.Should().Contain("SelectLibraryRow(row, focusGrid: true);");
        jumpPositioning.Should().Contain("if (focusGrid)");
        jumpPositioning.Should().Contain("libraryRowsGrid.Focus();");
    }

    [Fact]
    public void Inactive_editor_reload_does_not_steal_browsing_focus()
    {
        var source = File.ReadAllText(FindRepositoryFile("EditorWindow.xaml.cs"));
        var handler = ExtractMethodSource(
            source,
            "private void OnViewModelPropertyChanged",
            "private void FocusInitialField");

        handler.Should().Contain("if (IsActive)");
        handler.Should().Contain("FocusInitialField();");
    }

    [Fact]
    public void Result_grid_handles_shift_vertical_arrows_with_explicit_range_state()
    {
        var source = File.ReadAllText(FindRepositoryFile("LibraryRowsGridViewManager.cs"));
        var handler = ExtractMethodSource(
            source,
            "public bool HandleNavigationKey",
            "public void SelectAndPositionRowForJump");

        handler.Should().Contain("ModifierKeys.Shift");
        handler.Should().Contain("key is Key.Up or Key.Down");
        handler.Should().Contain("SelectKeyboardRange(key == Key.Up ? -1 : 1);");
        handler.Should().Contain("key is Key.LeftShift or Key.RightShift");

        var rangeSelection = ExtractMethodSource(
            source,
            "private void SelectKeyboardRange",
            "private void SelectRowAt");

        rangeSelection.Should().Contain("rangeSelectionAnchorIndex ??= currentIndex;");
        rangeSelection.Should().Contain("rangeSelectionEndIndex.Value + offset");
        rangeSelection.Should().Contain("libraryRowsGrid.SelectedItems.Clear();");
        rangeSelection.Should().Contain("libraryRowsGrid.SelectedItem = activeRow;");
        rangeSelection.Should().Contain("libraryRowsGrid.SelectedItems.Add(row);");
        rangeSelection.Should().NotContain("libraryRowsGrid.CurrentCell");

        var windowXaml = File.ReadAllText(FindRepositoryFile("MainWindow.xaml"));
        var windowCode = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        windowXaml.Should().Contain("PreviewMouseLeftButtonDown=\"OnLibraryRowsGridPreviewMouseLeftButtonDown\"");
        windowCode.Should().Contain("libraryRowsGridViewManager.SelectRangeToRow(row)");
        source.Should().Contain("GetAdjacentNavigationOriginIndex(offset)");
    }

    [Fact]
    public void Main_window_positions_reloaded_selection_even_while_editor_is_open()
    {
        var source = File.ReadAllText(FindRepositoryFile("MainWindow.xaml.cs"));
        var handler = ExtractMethodSource(
            source,
            "private void OnBrowserSelectedRowRestored",
            "private async void OnBrowserSelectedRowAlignedToTopRequested");

        handler.Should().Contain("pendingEditorCloseSelectionRestore = row;");

        var editorOpenBranch = handler[
            handler.IndexOf("if (viewModel.Editor.IsEditorOpen)", StringComparison.Ordinal)..
            handler.IndexOf("RestoreLibraryRowsGridSelection(row, focusGrid: false);", StringComparison.Ordinal)];

        editorOpenBranch.Should().Contain("PositionLibraryRowsGridRow(row);");
        editorOpenBranch.Should().Contain("return;");
        editorOpenBranch.Should().NotContain("RestoreLibraryRowsGridSelection(row, focusGrid: false);");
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
        KeyBindingCommand(keyBindings, "Enter", "Control").Should().Contain("SaveCommand");
    }

    [Fact]
    public void Editor_dropdown_accepts_current_choice_with_plain_enter_or_tab()
    {
        var source = File.ReadAllText(FindRepositoryFile("EditorWindow.xaml.cs"));
        var handler = ExtractMethodSource(
            source,
            "private void OnEditableLookupPreviewKeyDown",
            "private static object? GetCurrentLookupChoice");
        var currentChoice = ExtractMethodSource(
            source,
            "private static object? GetCurrentLookupChoice",
            "private void OnEditableLookupLostKeyboardFocus");

        handler.Should().Contain("Keyboard.Modifiers is not ModifierKeys.None");
        handler.Should().Contain("Key.Enter or Key.Return or Key.Tab");
        handler.Should().Contain("GetCurrentLookupChoice(comboBox)");
        currentChoice.Should().Contain("comboBox.SelectedItem");
        currentChoice.Should().Contain("Keyboard.FocusedElement is ComboBoxItem");
        currentChoice.Should().Contain("comboBox.Items.CurrentItem");
        currentChoice.Should().Contain("comboBox.Items.Count > 0 ? comboBox.Items[0] : null");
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
    public void Settings_menu_exposes_keyboard_first_quick_reference()
    {
        var mainWindow = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        var quickReferenceItem = mainWindow
            .Descendants(PresentationNamespace + "MenuItem")
            .Single(element => element.Attribute("Header")?.Value == "Quick Reference...");
        var quickReference = XDocument.Load(FindRepositoryFile("QuickReferenceWindow.xaml"));
        var headings = quickReference
            .Descendants(PresentationNamespace + "TextBlock")
            .Where(element => HasAutomationId(element, "KeyboardShortcutsHeading")
                || HasAutomationId(element, "BrowsingHeading"))
            .ToArray();

        quickReferenceItem.Attribute("Command")?.Value.Should().Contain("ShowQuickReferenceCommand");
        GetAutomationId(quickReferenceItem).Should().Be("QuickReferenceMenuItem");
        headings.Select(element => element.Attribute("Text")?.Value)
            .Should().StartWith("Keyboard shortcuts", "Browsing and finding music");
        quickReference.ToString().Should().Contain("Ctrl+N");
        quickReference.ToString().Should().Contain("Backups and data transfer");
    }

    [Fact]
    public void Text_size_setting_uses_live_semantic_resources_while_glyphs_remain_fixed()
    {
        var mainWindow = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        var editor = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));
        var typographySource = File.ReadAllText(FindRepositoryFile("TypographyResources.cs"));
        var setting = mainWindow
            .Descendants(PresentationNamespace + "MenuItem")
            .Single(element => HasAutomationId(element, "TextSizeMenuItem"));
        var settingCommands = setting.Elements(PresentationNamespace + "MenuItem").ToArray();

        typographySource.Should().ContainAll(
            "resources.MergedDictionaries.IndexOf(current)",
            "resources.MergedDictionaries.RemoveAt(index)",
            "resources.MergedDictionaries.Insert(index, replacement)",
            "replacement[\"LibraryGridRowHeight\"] = 20d + offset");
        foreach (var resourceKey in new[]
            {
                "TextSize.Small",
                "TextSize.Body",
                "TextSize.Emphasis",
                "TextSize.Large",
                "TextSize.Heading",
                "TextSize.Title",
                "LibraryGridRowHeight"
            })
        {
            typographySource.Should().Contain(resourceKey);
        }
        mainWindow.Root!.Attribute("FontSize")?.Value.Should().Be("{DynamicResource TextSize.Body}");
        editor.Root!.Attribute("FontSize")?.Value.Should().Be("{DynamicResource TextSize.Body}");
        setting.Attribute("Header")?.Value.Should().Contain("TextSize.MenuHeader");
        settingCommands.Select(GetAutomationId).Should().Equal(
            "DecreaseTextSizeMenuItem",
            "ResetTextSizeMenuItem",
            "IncreaseTextSizeMenuItem");

        mainWindow.Descendants(PresentationNamespace + "TextBlock")
            .Single(element => element.Attribute("Text")?.Value == "◆")
            .Attribute("FontSize")?.Value.Should().Be("9");
        editor.Descendants(PresentationNamespace + "Button")
            .Single(element => GetAutomationId(element) == "RefreshFilepathsButton")
            .Attribute("FontSize")?.Value.Should().Be("13");
    }

    [Fact]
    public void Folder_tree_uses_the_windows_default_music_player_without_a_player_settings_menu_or_catalog_track_command()
    {
        var mainWindow = XDocument.Load(FindRepositoryFile("MainWindow.xaml"));
        var folderTree = XDocument.Load(FindRepositoryFile("FolderTreePane.xaml"));
        var editor = XDocument.Load(FindRepositoryFile("EditorWindow.xaml"));

        mainWindow.Descendants(PresentationNamespace + "MenuItem")
            .SelectMany(element => element.Attributes())
            .Where(attribute => attribute.Name.LocalName is "AutomationId" or "AutomationProperties.AutomationId")
            .Select(attribute => attribute.Value)
            .Should().NotContain(value => value.Contains("Player", StringComparison.Ordinal));
        ElementForAutomationId(folderTree, "FolderTreePlayInMusicPlayerButton")
            .Attribute("Command")?.Value.Should().Be("{Binding PlayInMusicPlayerCommand}");
        editor.Descendants()
            .SelectMany(element => element.Attributes())
            .Where(attribute => attribute.Name.LocalName is "AutomationId" or "AutomationProperties.AutomationId")
            .Select(attribute => attribute.Value)
            .Should().NotContain(value => value.Contains("PlayCatalogTrack", StringComparison.Ordinal));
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

    private static XElement ElementForName(XDocument document, string name)
    {
        return document.Descendants()
            .Single(element => element.Attribute(XamlNamespace + "Name")?.Value == name);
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

    private static string ExtractMethodSource(
        string source,
        string methodStartText,
        string nextMethodStartText)
    {
        var methodStart = source.IndexOf(methodStartText, StringComparison.Ordinal);
        methodStart.Should().BeGreaterThanOrEqualTo(0);
        var methodEnd = source.IndexOf(nextMethodStartText, methodStart, StringComparison.Ordinal);
        methodEnd.Should().BeGreaterThan(methodStart);
        return source[methodStart..methodEnd];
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

    private static string FindRepositoryDirectory()
    {
        var solutionPath = FindRepositoryFile("MusicLibrary.slnx");
        return Path.GetDirectoryName(solutionPath)!;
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
