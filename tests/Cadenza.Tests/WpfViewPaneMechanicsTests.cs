using System.Xml.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using FluentAssertions;

namespace Cadenza.Tests;

// Guards source-level WPF layout and input contracts shared by browse, editor, and settings surfaces.
public sealed class WpfViewPaneMechanicsTests
{
    private const int NoViewportBoundary = (int)DataGridRowViewportBoundary.None;
    private const int StartViewportBoundary = (int)DataGridRowViewportBoundary.Start;
    private const int EndViewportBoundary = (int)DataGridRowViewportBoundary.End;
    private static readonly XNamespace PresentationNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void Database_setup_offers_an_explicit_choice_to_trust_a_self_signed_certificate()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "DatabaseSetupWindow.xaml")));
        var encryptCheckBox = ElementForName(document, "EncryptCheckBox");
        var trustCheckBox = ElementForName(document, "TrustServerCertificateCheckBox");

        encryptCheckBox.Attribute("IsChecked")?.Value.Should().Be("True");
        trustCheckBox.Attribute("IsChecked")?.Value.Should().Be("False");
        trustCheckBox.Attribute("ToolTip")?.Value.Should().Contain("skips certificate validation");
    }

    [Fact]
    public void View_pane_data_grid_is_configured_for_row_selection_only()
    {
        var dataGrid = LoadLibraryRowsGrid();

        dataGrid.Attribute("SelectionMode")?.Value.Should().Be("Extended");
        dataGrid.Attribute("SelectionUnit")?.Value.Should().Be("FullRow");
    }

    [Fact]
    public void Ordinary_grid_keyboard_navigation_participates_in_editor_viewport_takeover()
    {
        var codeBehind = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml.cs")));
        var handlerStart = codeBehind.IndexOf(
            "private bool HandleLibraryRowsNavigationKey",
            StringComparison.Ordinal);
        var nextHandlerStart = codeBehind.IndexOf(
            "private bool HandleFolderTreeRowsNavigationKey",
            handlerStart,
            StringComparison.Ordinal);
        var handler = codeBehind[handlerStart..nextHandlerStart];

        handler.Should().Contain("BeginUserViewChange();");
        handler.Should().Contain("ScheduleUserViewChangeSettlement();");
    }

    [Theory]
    [InlineData(Key.Up, ModifierKeys.None, 2, 2, 1, NoViewportBoundary, false)]
    [InlineData(Key.Down, ModifierKeys.None, 2, 2, 3, NoViewportBoundary, false)]
    [InlineData(Key.Up, ModifierKeys.None, 0, 2, 0, StartViewportBoundary, false)]
    [InlineData(Key.Down, ModifierKeys.None, 4, 2, 4, EndViewportBoundary, false)]
    [InlineData(Key.PageUp, ModifierKeys.None, 2, 2, 0, StartViewportBoundary, false)]
    [InlineData(Key.PageDown, ModifierKeys.None, 2, 2, 4, EndViewportBoundary, false)]
    [InlineData(Key.Home, ModifierKeys.None, 2, 2, 0, StartViewportBoundary, false)]
    [InlineData(Key.End, ModifierKeys.None, 2, 2, 4, EndViewportBoundary, false)]
    [InlineData(Key.Home, ModifierKeys.Control, 2, 2, 0, StartViewportBoundary, true)]
    [InlineData(Key.End, ModifierKeys.Control, 2, 2, 4, EndViewportBoundary, true)]
    [InlineData(Key.Up, ModifierKeys.None, -1, 2, 1, NoViewportBoundary, false)]
    [InlineData(Key.Down, ModifierKeys.None, -1, 2, 3, NoViewportBoundary, false)]
    [InlineData(Key.PageUp, ModifierKeys.None, -1, 2, 0, StartViewportBoundary, false)]
    [InlineData(Key.PageDown, ModifierKeys.None, -1, 2, 4, EndViewportBoundary, false)]
    public void Shared_vertical_navigation_resolves_targets_from_the_current_or_topmost_visible_row(
        Key key,
        ModifierKeys modifiers,
        int currentIndex,
        int missingSelectionOriginIndex,
        int expectedTargetIndex,
        int expectedBoundary,
        bool expectedHorizontalReset)
    {
        var handled = DataGridVerticalNavigation.TryResolve(
            key,
            modifiers,
            itemCount: 5,
            currentIndex,
            missingSelectionOriginIndex,
            pageSize: 2,
            out var request);

        handled.Should().BeTrue();
        request.Should().Be(new DataGridVerticalNavigationRequest(
            expectedTargetIndex,
            (DataGridRowViewportBoundary)expectedBoundary,
            expectedHorizontalReset));
    }

    [Theory]
    [InlineData(Key.Left, ModifierKeys.None, 5)]
    [InlineData(Key.Up, ModifierKeys.Shift, 5)]
    [InlineData(Key.Home, ModifierKeys.Alt, 5)]
    [InlineData(Key.Home, ModifierKeys.None, 0)]
    public void Shared_vertical_navigation_rejects_unsupported_keys_modifiers_and_empty_results(
        Key key,
        ModifierKeys modifiers,
        int itemCount)
    {
        DataGridVerticalNavigation.TryResolve(
                key,
                modifiers,
                itemCount,
                currentIndex: 0,
                missingSelectionOriginIndex: 0,
                pageSize: 2,
                out _)
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Main_window_is_resizable_with_defined_minimum_size()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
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
            File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", fileName)))
                .Should().Contain("WindowResizeHitTarget.Attach(this);");
        }

        File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "DetachedFolderTreeWindow.xaml.cs")))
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var treeView = document
            .Descendants(PresentationNamespace + "TreeView")
            .Single(element => HasAutomationId(element, "NavigationTree"));

        treeView.Attribute("Padding")?.Value.Should().Be("4,6,4,0");
    }

    [Fact]
    public void Library_data_selector_is_an_accessible_optional_single_choice_group()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var selector = ElementForName(document, "LibraryDataScopeSelector");
        selector.Name.LocalName.Should().Be(nameof(TierSelectorPanel));
        selector.Attributes().Should().Contain(attribute =>
            attribute.Name.LocalName == "AutomationProperties.Name"
            && attribute.Value == "Library data selector");
        var buttons = selector
            .Elements(PresentationNamespace + "RadioButton")
            .ToArray();

        buttons.Select(button => button.Attribute("Content")?.Value)
            .Should().Equal("ALL", "{Binding TierLabels.Curated}", "{Binding TierLabels.Staging}", "{Binding TierLabels.Secondary}");
        foreach (var button in buttons)
        {
            button.Attribute("GroupName")?.Value.Should().Be("LibraryDataScope");
            button.Attributes().Should().Contain(attribute =>
                attribute.Name.LocalName == "AutomationProperties.AutomationId");
            button.Attributes().Should().Contain(attribute =>
                attribute.Name.LocalName == "AutomationProperties.Name");
            button.Attribute("Command")?.Value.Should().Contain("DataScopeCommand");
            button.Attribute("IsChecked")?.Value.Should().Contain("DataScopeSelected");
        }

        buttons.Single(button => button.Attribute("Content")?.Value == "ALL")
            .Attribute("Visibility").Should().BeNull();
        foreach (var optionalButton in buttons.Where(button => button.Attribute("Content")?.Value != "ALL"))
        {
            optionalButton.Attribute("Visibility")?.Value
                .Should().Contain("DataScopeAvailable");
        }
    }

    [Fact]
    public void Tier_selector_gives_a_renamed_button_more_room_and_recovers_equal_widths_when_possible()
    {
        WpfTestThread.Run(() =>
        {
            const double width = 247; // The minimum sidebar width minus its border and selector margins.
            var (selector, buttons) = CreateTierSelector();
            var secondary = buttons[^1];
            secondary.IsChecked = true;
            ArrangeTierSelector(selector, width);
            buttons.Should().OnlyContain(button => button.ActualWidth == width / 4);
            var singleLineHeight = selector.ActualHeight;

            secondary.Content = "SECONDARY";
            ArrangeTierSelector(selector, width);

            secondary.ActualWidth.Should().BeGreaterThan(width / 4);
            buttons.Take(3).Should().OnlyContain(button => button.ActualWidth < width / 4);
            buttons.Sum(button => button.ActualWidth).Should().BeApproximately(width, 0.001);
            selector.ActualHeight.Should().Be(singleLineHeight);
            secondary.IsChecked.Should().BeTrue();

            TypographyResources.Apply(selector.Resources, 4);
            ArrangeTierSelector(selector, width);
            secondary.ActualWidth.Should().BeGreaterThan(width / 4);
            selector.ActualHeight.Should().Be(singleLineHeight);

            ArrangeTierSelector(selector, 380);
            buttons.Should().OnlyContain(button => button.ActualWidth == 95);

            buttons[2].Visibility = Visibility.Collapsed;
            ArrangeTierSelector(selector, 380);
            buttons.Where(button => button.Visibility == Visibility.Visible)
                .Should().OnlyContain(button => Math.Abs(button.ActualWidth - 380d / 3) < 0.001);
        });
    }

    [Fact]
    public void Tier_selector_wraps_a_long_label_without_widening_the_row_or_wrapping_short_labels()
    {
        WpfTestThread.Run(() =>
        {
            const double width = 247;
            var (selector, buttons) = CreateTierSelector();
            ArrangeTierSelector(selector, width);
            var singleLineHeight = selector.ActualHeight;
            var shortLabelHeight = Caption(buttons[0]).ActualHeight;
            var secondary = buttons[^1];
            var longLabel = new string('W', 64);

            secondary.Content = longLabel;
            ArrangeTierSelector(selector, width);

            selector.ActualWidth.Should().Be(width);
            selector.ActualHeight.Should().BeGreaterThan(singleLineHeight);
            secondary.ActualWidth.Should().BeGreaterThan(width / 4);
            Caption(secondary).Text.Should().Be(longLabel);
            Caption(secondary).TextTrimming.Should().Be(TextTrimming.None);
            Caption(buttons[0]).ActualHeight.Should().Be(shortLabelHeight);
            buttons.Sum(button => button.ActualWidth).Should().BeApproximately(width, 0.001);
        });

        static TextBlock Caption(RadioButton button) =>
            (TextBlock)((Border)button.Template.FindName("ScopeButtonBorder", button)).Child;
    }

    [Fact]
    public void Persistent_application_errors_are_collapsible_and_scroll_beside_settings()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var scroll = ElementForAutomationId(document, "PersistentStorageErrors");
        var border = scroll.Parent!;
        var gear = ElementForAutomationId(document, "SettingsButton");

        border.Parent.Should().BeSameAs(gear.Parent);
        var sidebar = border.Ancestors(PresentationNamespace + "Border").Single();
        sidebar.Attribute("Grid.Column")!.Value.Should().Be("0");
        sidebar.Attribute("Visibility").Should().BeNull();
        gear.Attribute("VerticalAlignment")!.Value.Should().Be("Bottom");
        border.Attribute("VerticalAlignment")!.Value.Should().Be("Bottom");
        border.Attribute("Visibility")!.Value.Should().Contain("HasPersistentErrors");
        border.Attribute("MaxHeight")!.Value.Should().Be("135");
        border.Attribute("MaxWidth")!.Value.Should().Be("240");
        scroll.Attribute("VerticalScrollBarVisibility")!.Value.Should().Be("Auto");
        scroll.Attribute("Focusable")!.Value.Should().Be("True");
        scroll.Attribute("AutomationProperties.Name")!.Value.Should().Be("Application errors");
        var text = scroll.Element(PresentationNamespace + "TextBlock")!;
        text.Attribute("TextWrapping")!.Value.Should().Be("Wrap");
        text.Attribute("Foreground")!.Value.Should().Be("DarkRed");
        text.Attribute("Text")!.Value.Should().Be("{Binding PersistentErrors}");
    }

    [Fact]
    public void Folder_tree_error_reason_is_readable_without_hovering()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Controls", "FolderTreePane.xaml")));
        var text = ElementForAutomationId(document, "FolderTreeSelectedRepairReason");
        text.Attribute("Text")!.Value.Should().Contain("SelectedRepairReason");
        text.Attribute("TextWrapping")!.Value.Should().Be("Wrap");
        text.Attribute("AutomationProperties.LiveSetting")!.Value.Should().Be("Polite");
    }

    [Fact]
    public void Source_editor_uses_accessible_full_path_and_tier_fields()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "ManageGenresWindow.xaml")));
        var path = ElementForAutomationId(document, "GenreSourcePathInput");
        path.Attribute("AutomationProperties.Name")!.Value.Should().Be("Full source folder path");
        var tier = ElementForAutomationId(document, "GenreSourceTierPicker");
        tier.Attribute("AutomationProperties.Name")!.Value.Should().Be("Source tier");
        tier.Attribute("ItemsSource")!.Value.Should().Contain("TierOptions");
        tier.Attribute("SelectedValuePath")!.Value.Should().Be("Role");
        tier.Attribute("DisplayMemberPath")!.Value.Should().Be("Label");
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
            comboBox.Attribute("IsSynchronizedWithCurrentItem")?.Value.Should().Be("False");
            comboBox.Attribute("ItemsSource")?.Value.Should().Contain(expectedSuggestionSources[automationId]);
            comboBox.Attribute("Text")?.Value.Should().Contain("UpdateSourceTrigger=Explicit");
            comboBox.Attribute("TextBoxBase.TextChanged")?.Value.Should().Be("OnEditableLookupTextChanged");
            comboBox.Attribute("SelectionChanged")?.Value.Should().Be("OnEditableLookupSelectionChanged");
            comboBox.Attribute("PreviewKeyDown")?.Value.Should().Be("OnEditableLookupPreviewKeyDown");
            comboBox.Attribute("LostKeyboardFocus")?.Value.Should().Be("OnEditableLookupLostKeyboardFocus");
        }

        var source = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml.cs")));
        source.Should().NotContain("comboBox.Items.CurrentItem");
        source.Should().Contain("ResetEditableLookupControls()");
        source.Should().Contain("comboBox.GetBindingExpression(ComboBox.TextProperty)?.UpdateTarget();");
    }

    [Fact]
    public void Editor_enabled_combo_boxes_use_white_field_background()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));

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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
    public void Catalog_toolbar_separates_disc_actions_from_creation_and_editing_actions()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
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
        play.Attribute("ToolTip")?.Value.Should().Contain("best filename match");
        play.Attribute("ToolTip")?.Value.Should().Contain("first file");
        list.Attribute("ToolTip")?.Value.Should().Contain("same best filename match");
        list.Attribute("ToolTip")?.Value.Should().Contain("first file");
    }

    [Fact]
    public void Catalog_row_double_click_routes_to_the_configured_view_model_command()
    {
        var source = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml.cs")));
        var handlerStart = source.IndexOf(
            "private void OnLibraryRowsGridMouseDoubleClick",
            StringComparison.Ordinal);
        var handlerEnd = source.IndexOf(
            "private void OnLibraryRowsGridPreviewKeyDown",
            handlerStart,
            StringComparison.Ordinal);

        handlerStart.Should().BeGreaterThanOrEqualTo(0);
        handlerEnd.Should().BeGreaterThan(handlerStart);
        var handler = source[handlerStart..handlerEnd];
        handler.Should().Contain("SelectSingleLibraryRow(row);");
        handler.Should().Contain("ExecuteCommandIfAvailable(viewModel.CatalogRowDoubleClickCommand)");
        handler.Should().NotContain("InteractionSettings.DoubleClickAction");
        handler.Should().NotContain("PlayDiscCommand");
        handler.Should().NotContain("OpenSelectionEditorCommand");
        handler.Should().Contain("DataGridRow");
    }

    [Fact]
    public void Every_button_has_an_explanatory_tooltip_and_disabled_buttons_can_show_it()
    {
        var xamlFiles = Directory.GetFiles(Path.Combine(FindRepositoryDirectory(), "src", "Cadenza"), "*.xaml", SearchOption.AllDirectories);

        xamlFiles.Should().Contain(path => Path.GetFileName(path) == "MainWindow.xaml");
        xamlFiles.Should().Contain(path => Path.GetFileName(path) == "EditorWindow.xaml");
        xamlFiles.Should().Contain(path => Path.GetFileName(path) == "FolderTreePane.xaml");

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

        var app = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "App.xaml")));
        var buttonStyle = app.Descendants(PresentationNamespace + "Style")
            .Single(style => style.Attribute("TargetType")?.Value == "{x:Type Button}");
        var disabledTooltipSetters = buttonStyle.Descendants(PresentationNamespace + "Setter")
            .Where(setter => setter.Attribute("Property")?.Value == "ToolTipService.ShowOnDisabled"
                && setter.Attribute("Value")?.Value == "True")
            .ToArray();
        disabledTooltipSetters.Should().ContainSingle();
    }

    [Fact]
    public void Editor_fields_have_expected_tab_order()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
        var expectedOrder = new[]
        {
            "DiscTitleBox",
            "DiscIndexBox",
            "MediaBox",
            "FiledUnderBox",
            "DiscLabelBox",
            "SoundQualityBox",
            "FileFormatBox",
            "FileCodecBox",
            "FileBitRateBox",
            "FileBitDepthBox",
            "FileSampleRateBox",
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
    public void Editor_uses_sentence_case_notes_labels()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
        var labels = document
            .Descendants(PresentationNamespace + "TextBlock")
            .Select(element => element.Attribute("Text")?.Value)
            .ToArray();

        labels.Should().Contain("Music notes");
        labels.Should().Contain("Disc notes");
        labels.Should().NotContain("Music Notes");
    }

    [Fact]
    public void Editor_defines_keyboard_shortcuts_for_toolbar_actions()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
        var keyBindings = document
            .Descendants(PresentationNamespace + "KeyBinding")
            .ToArray();

        KeyBindingCommand(keyBindings, "N", "Control").Should().Contain("NewMusicCommand");
        KeyBindingCommand(keyBindings, "D", "Control").Should().Contain("NewDiscCommand");
        KeyBindingCommand(keyBindings, "E", "Control").Should().Contain("EditDiscCommand");
        KeyBindingCommand(keyBindings, "Enter", "Control").Should().Contain("SaveCommand");
    }

    [Fact]
    public void Editor_places_media_with_filed_under_disc_metadata()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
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
        var mainWindow = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var quickReferenceItem = mainWindow
            .Descendants(PresentationNamespace + "MenuItem")
            .Single(element => element.Attribute("Header")?.Value == "Quick Reference...");
        var quickReference = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "QuickReferenceWindow.xaml")));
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
    public void Manage_genres_is_the_audio_source_settings_entry_point()
    {
        var mainWindow = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var dialog = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "ManageGenresWindow.xaml")));
        ElementForAutomationId(mainWindow, "ManageGenresMenuItem").Attribute("Command")?.Value.Should().Contain("ManageGenresCommand");
        ElementForAutomationId(dialog, "FoldersWithoutGenreButton").Attribute("Command")?.Value.Should().Contain("EditSourcesWithoutGenreCommand");
        mainWindow.Descendants(PresentationNamespace + "MenuItem")
            .Should().NotContain(element => HasAutomationId(element, "AudioStorageFoldersMenuItem")
                || HasAutomationId(element, "CheckForUpdatesMenuItem"));
    }

    [Fact]
    public void Text_size_setting_uses_live_semantic_resources_while_glyphs_remain_fixed()
    {
        var mainWindow = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var editor = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
        var typographySource = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Mechanics", "TypographyResources.cs")));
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
            .Single(element => element.Attribute("Text")?.Value == "*")
            .Attribute("FontSize")?.Value.Should().Be("9");
        editor.Descendants(PresentationNamespace + "Button")
            .Single(element => GetAutomationId(element) == "RefreshFilepathsButton")
            .Attribute("FontSize")?.Value.Should().Be("13");
    }

    [Fact]
    public void Folder_tree_uses_the_windows_default_music_player_without_a_player_settings_menu_or_catalog_track_command()
    {
        var mainWindow = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var folderTree = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Controls", "FolderTreePane.xaml")));
        var editor = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));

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
    public void Editor_has_collapsible_file_and_blu_ray_audio_metadata_section()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "EditorWindow.xaml")));
        var leftSection = SectionBorderForAutomationId(document, "FileFormatBox");
        var rightSection = SectionBorderForAutomationId(document, "FileSampleRateBox");
        var leftFields = ElementForName(document, "AudioFormatLeftFields");
        var rightFields = ElementForName(document, "AudioFormatRightFields");

        leftSection.Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.HasAudioFormatMetadata");
        leftSection.Attribute("Grid.Column")?.Value.Should().Be("0");
        rightSection.Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.HasSelectedAudioFormat");
        rightSection.Attribute("Grid.Column")?.Value.Should().Be("2");
        rightSection.Should().NotBeSameAs(leftSection);
        leftSection.Descendants(PresentationNamespace + "ComboBox")
            .Select(GetAutomationId)
            .Should().Equal("FileFormatBox", "FileCodecBox");
        rightSection.Descendants(PresentationNamespace + "ComboBox")
            .Select(GetAutomationId)
            .Should().Equal("FileBitRateBox", "FileBitDepthBox", "FileSampleRateBox");
        leftFields.Descendants(PresentationNamespace + "ComboBox")
            .Select(GetAutomationId)
            .Should().Equal("FileFormatBox", "FileCodecBox");
        rightFields.Descendants(PresentationNamespace + "ComboBox")
            .Select(GetAutomationId)
            .Should().Equal("FileBitRateBox", "FileBitDepthBox", "FileSampleRateBox");
        ElementForAutomationId(document, "FileBitRateBox").Attribute("Grid.Row")?.Value.Should().Be("0");
        ElementForAutomationId(document, "FileBitDepthBox").Attribute("Grid.Row")?.Value.Should().Be("0");
        ElementForAutomationId(document, "FileSampleRateBox").Attribute("Grid.Row")?.Value.Should().Be("1");
        ElementForAutomationId(document, "FileFormatBox").Attribute("TabIndex")?.Value.Should().Be("45");
        ElementForAutomationId(document, "FileCodecBox").Attribute("TabIndex")?.Value.Should().Be("46");
        ElementForAutomationId(document, "FileBitRateBox").Attribute("TabIndex")?.Value.Should().Be("47");
        ElementForAutomationId(document, "FileBitDepthBox").Attribute("TabIndex")?.Value.Should().Be("47");
        ElementForAutomationId(document, "FileSampleRateBox").Attribute("TabIndex")?.Value.Should().Be("48");
        ElementForAutomationId(document, "FileBitDepthBox")
            .Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.IsLosslessAudioFormat");
        ElementForAutomationId(document, "FileCodecBox")
            .Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.IsLossyAudioFormat");
        ElementForAutomationId(document, "FileBitRateBox")
            .Attribute("Visibility")?.Value.Should().Contain("SelectedDisc.IsLossyAudioFormat");
    }

    [Fact]
    public void Settings_menu_exposes_persisted_library_interaction_choices()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var openInEditor = ElementForAutomationId(document, "DoubleClickOpenInEditorMenuItem");
        var playDisc = ElementForAutomationId(document, "DoubleClickPlayDiscMenuItem");
        var alternateMediaKey = ElementForAutomationId(document, "AlternateMediaKeyHandlingMenuItem");

        ElementForAutomationId(document, "DoubleClickActionMenuItem")
            .Attribute("Header")?.Value.Should().Be("Double-click action");
        openInEditor.Attribute("IsCheckable")?.Value.Should().Be("True");
        openInEditor.Attribute("IsChecked")?.Value
            .Should().Contain("InteractionSettings.IsOpenInEditorSelected");
        openInEditor.Attribute("Command")?.Value
            .Should().Contain("InteractionSettings.SelectOpenInEditorCommand");
        playDisc.Attribute("IsCheckable")?.Value.Should().Be("True");
        playDisc.Attribute("IsChecked")?.Value
            .Should().Contain("InteractionSettings.IsPlayDiscSelected");
        playDisc.Attribute("Command")?.Value
            .Should().Contain("InteractionSettings.SelectPlayDiscCommand");
        alternateMediaKey.Attribute("IsCheckable")?.Value.Should().Be("True");
        alternateMediaKey.Attribute("IsChecked")?.Value
            .Should().Contain("InteractionSettings.UseAlternateMediaKeyHandling");
        alternateMediaKey.Attribute("Command")?.Value
            .Should().Contain("InteractionSettings.ToggleAlternateMediaKeyHandlingCommand");
        alternateMediaKey.Attribute("ToolTip")?.Value
            .Should().Be("Use this if the media key is not reliably captured on your setup.");
    }

    [Fact]
    public void Main_window_media_key_routes_share_one_context_play_mechanic_and_clean_up_the_native_hook()
    {
        var source = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml.cs")));

        source.Should().Contain("windowMessageSource?.AddHook(OnWindowMessage);");
        source.Should().Contain("windowMessageSource.RemoveHook(OnWindowMessage);");
        source.Should().Contain("MediaKeyInputRouting.IsStandardMediaPlayPause(");
        source.Should().Contain("MediaKeyInputRouting.IsNativeMediaPlayPause(");
        source.Should().Contain("viewModel.InteractionSettings.UseAlternateMediaKeyHandling");
        source.Should().Contain("return new IntPtr(1);");
        source.Should().Contain("case Key.P:");
        source.Should().Contain("TryPlayCurrentContext();");

        var playMethodStart = source.IndexOf(
            "private bool TryPlayCurrentContext()",
            StringComparison.Ordinal);
        var nextMethodStart = source.IndexOf(
            "private static bool ExecuteCommandIfAvailable",
            playMethodStart,
            StringComparison.Ordinal);
        playMethodStart.Should().BeGreaterThanOrEqualTo(0);
        nextMethodStart.Should().BeGreaterThan(playMethodStart);
        var playMethod = source[playMethodStart..nextMethodStart];
        playMethod.Should().Contain("viewModel.IsFolderTreeActive");
        playMethod.Should().Contain("PlayInMusicPlayerCommand");
        playMethod.Should().Contain("viewModel.PlayDiscCommand");
    }

    [Fact]
    public void Restored_catalog_row_is_selected_after_the_replacement_items_source_is_bound()
    {
        var source = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml.cs")));

        source.Should().Contain("RestoreLibraryRowsGridSelectionAfterBinding(row, focusGrid: false);");
        source.Should().Contain("ReferenceEquals(viewModel.Browser.SelectedRow, row)");
        source.Should().Contain("DispatcherPriority.Loaded");
        source.Should().Contain("RestoreLibraryRowsGridSelection(row, focusGrid);");
    }

    [Fact]
    public void Missing_scope_disc_resets_the_catalog_grid_viewport_without_selecting_a_row()
    {
        var source = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml.cs")));

        source.Should().Contain("RowsViewportResetRequested += OnBrowserRowsViewportResetRequested;");
        source.Should().Contain("RowsViewportResetRequested -= OnBrowserRowsViewportResetRequested;");
        source.Should().Contain("libraryRowsGridViewManager.ScheduleViewportReset();");
    }

    private static (TierSelectorPanel Selector, RadioButton[] Buttons) CreateTierSelector()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
        var markup = new XElement(document.Descendants(PresentationNamespace + "Style")
            .Single(style => (string?)style.Attribute(XamlNamespace + "Key") == "DataScopeSelectorButton"));
        markup.Attribute(XamlNamespace + "Key")!.Remove();
        var style = (Style)XamlReader.Parse(markup.ToString());
        var selector = new TierSelectorPanel();
        TypographyResources.Apply(selector.Resources, 0);
        var buttons = new[] { "ALL", "PRIME", "NEW", "2nd SORT" }
            .Select(label => new RadioButton { Content = label, Style = style, GroupName = "LibraryDataScope" })
            .ToArray();
        foreach (var button in buttons)
        {
            selector.Children.Add(button);
        }
        return (selector, buttons);
    }

    private static void ArrangeTierSelector(TierSelectorPanel selector, double width)
    {
        selector.UpdateLayout();
        selector.Measure(new Size(width, double.PositiveInfinity));
        selector.Arrange(new Rect(0, 0, width, selector.DesiredSize.Height));
        selector.UpdateLayout();
    }

    private static XElement LoadLibraryRowsGrid()
    {
        var document = XDocument.Load(FindRepositoryFile(Path.Combine("src", "Cadenza", "Windows", "MainWindow.xaml")));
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
        var buildPropertiesPath = FindRepositoryFile("Directory.Build.props");
        return Path.GetDirectoryName(buildPropertiesPath)!;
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
