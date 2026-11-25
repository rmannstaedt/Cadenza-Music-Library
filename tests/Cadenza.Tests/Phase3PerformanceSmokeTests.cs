using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using FluentAssertions;

namespace Cadenza.Tests;

// Measures startup and common desktop actions against performance thresholds on the selected executable.
[Collection("WPF UI automation")]
public sealed class Phase3PerformanceSmokeTests
{
    private static readonly TimeSpan StartupRegressionThreshold = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan UiActionRegressionThreshold = TimeSpan.FromSeconds(3);
    private readonly ITestOutputHelper output;
    private readonly PerformanceArtifactTarget artifactTarget;

    public Phase3PerformanceSmokeTests(ITestOutputHelper output)
    {
        this.output = output;
        artifactTarget = PerformanceArtifactTarget.Resolve(
            AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable(
                PerformanceArtifactTarget.ExecutablePathEnvironmentVariable),
            Environment.GetEnvironmentVariable(
                PerformanceArtifactTarget.VariantEnvironmentVariable));
    }

    [Fact]
    public void Startup_reaches_usable_state_or_shows_loading_feedback_within_regression_threshold()
    {
        var stopwatch = Stopwatch.StartNew();

        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        WaitUntil(() =>
            GridContainsText(window, "Concerto for Orchestra")
            || FindByAutomationId(window, "StatusMessage").Name.Contains("Loading", StringComparison.OrdinalIgnoreCase));

        stopwatch.Stop();
        ReportMeasurement("startup-feedback", stopwatch.Elapsed, app.Application);

        stopwatch.Elapsed.Should().BeLessThan(
            StartupRegressionThreshold,
            "startup should reach a usable row browser or loading feedback without an obvious regression");

        stopwatch.Start();
        WaitForGridText(window, "Concerto for Orchestra");
        stopwatch.Stop();
        ReportMeasurement("startup-usable", stopwatch.Elapsed, app.Application);
    }

    [Fact]
    public void Cached_search_completes_within_regression_threshold()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var searchBox = FindByAutomationId(window, "SearchBox").AsTextBox();
        var clearSearchButton = FindByAutomationId(window, "ClearSearchButton").AsButton();
        WaitForGridText(window, "Concerto for Orchestra");

        searchBox.Text = "beethoven";
        WaitForGridText(window, "Symphony No. 5");
        clearSearchButton.Invoke();
        WaitForGridText(window, "Concerto for Orchestra");

        var stopwatch = Stopwatch.StartNew();
        searchBox.Text = "beethoven";
        WaitUntil(() =>
            GridContainsText(window, "Symphony No. 5")
            && !GridContainsText(window, "Concerto for Orchestra"));
        stopwatch.Stop();
        ReportMeasurement("cached-search", stopwatch.Elapsed, app.Application);

        stopwatch.Elapsed.Should().BeLessThan(
            UiActionRegressionThreshold,
            "cached search should complete within the automated regression threshold");
    }

    [Fact]
    public void Editor_open_completes_within_regression_threshold()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        var editButton = SelectGridTextAndWaitForEditButton(window, "Concerto for Orchestra");

        var stopwatch = Stopwatch.StartNew();
        editButton.Invoke();
        var editorWindow = WaitForEditorWindow(app.Application, automation);
        WaitForAutomationId(editorWindow, "DiscTitleBox");
        stopwatch.Stop();
        ReportMeasurement("editor-open", stopwatch.Elapsed, app.Application);

        stopwatch.Elapsed.Should().BeLessThan(
            UiActionRegressionThreshold,
            "opening the editor should not show an obvious responsiveness regression");
    }

    [Fact]
    public void Editor_close_completes_within_regression_threshold()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        SelectGridTextAndWaitForEditButton(window, "Concerto for Orchestra").Invoke();
        var desktop = automation.GetDesktop();
        WaitForWindowTitle(desktop, "Edit Music");
        var closeButton = WaitForAutomationId(desktop, "EditorCancelButton").AsButton();

        var stopwatch = Stopwatch.StartNew();
        closeButton.Invoke();
        WaitUntil(() => !EditorWindowExists(app.Application, automation));
        stopwatch.Stop();
        ReportMeasurement("editor-close", stopwatch.Elapsed, app.Application);

        stopwatch.Elapsed.Should().BeLessThan(
            UiActionRegressionThreshold,
            "closing the editor should complete within the automated regression threshold");
    }

    [Fact]
    public void Ordinary_edit_save_completes_within_regression_threshold()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        SelectGridTextAndWaitForEditButton(window, "Concerto for Orchestra").Invoke();
        var desktop = automation.GetDesktop();
        WaitForWindowTitle(desktop, "Edit Music");
        var doneButton = WaitForAutomationId(desktop, "EditorDoneButton").AsButton();

        var stopwatch = Stopwatch.StartNew();
        doneButton.Invoke();
        WaitUntil(() => !EditorWindowExists(app.Application, automation));
        stopwatch.Stop();
        ReportMeasurement("editor-save", stopwatch.Elapsed, app.Application);

        stopwatch.Elapsed.Should().BeLessThan(
            UiActionRegressionThreshold,
            "saving an ordinary edit should complete within the automated regression threshold");
    }

    [Fact]
    public void View_selection_completes_within_regression_threshold()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        WaitForGridText(window, "Concerto for Orchestra");

        var stopwatch = Stopwatch.StartNew();
        WaitForAutomationId(window, "Music: Modern").Click();
        WaitUntil(() => FindByAutomationId(window, "SearchCaption").Name == "Search in View 'Music: Modern\\index'");
        WaitForGridText(window, "Concerto for Orchestra");
        stopwatch.Stop();
        ReportMeasurement("view-selection", stopwatch.Elapsed, app.Application);

        stopwatch.Elapsed.Should().BeLessThan(
            UiActionRegressionThreshold,
            "selecting a view should complete within the automated regression threshold");
    }

    [Fact]
    public void Folder_tree_unknown_tab_reopens_within_regression_threshold_for_a_large_inventory()
    {
        using var app = LaunchApplication(largeFolderTree: true);
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);
        FindByAutomationId(window, "NewDataScopeButton").Click();
        OpenNeoclassicalFolderTree(window);
        var tabs = WaitForAutomationId(window, "FolderTreeTabs");

        WaitForText(tabs, "Unknown").Click();
        WaitUntil(() => FindByAutomationId(window, "FolderTreeStatusText").Name.StartsWith(
            "8209 unmatched locations",
            StringComparison.Ordinal));
        var unknownGrid = WaitForAutomationId(window, "FolderTreeRowsGrid");
        WaitForText(unknownGrid, "Discovery 0001");
        WaitForText(tabs, "FILES").Click();
        WaitUntil(() => FindByAutomationId(window, "FolderTreeStatusText").Name.StartsWith(
            "0 audio files",
            StringComparison.Ordinal));

        var stopwatch = Stopwatch.StartNew();
        WaitForText(tabs, "Unknown").Click();
        WaitUntil(() => FindByAutomationId(window, "FolderTreeStatusText").Name.StartsWith(
            "8209 unmatched locations",
            StringComparison.Ordinal));
        WaitForText(WaitForAutomationId(window, "FolderTreeRowsGrid"), "Discovery 0001");
        stopwatch.Stop();
        ReportMeasurement("folder-tree-unknown-reopen", stopwatch.Elapsed, app.Application);

        stopwatch.Elapsed.Should().BeLessThan(
            UiActionRegressionThreshold,
            "returning to the large Unknown inventory should virtualize the grouped file rows");
    }

    private UiTestApplication LaunchApplication(bool largeFolderTree = false)
    {
        var startInfo = new ProcessStartInfo(artifactTarget.ExecutablePath)
        {
            WorkingDirectory = Path.GetDirectoryName(artifactTarget.ExecutablePath),
            UseShellExecute = false
        };
        startInfo.Environment["CADENZA_UI_TEST_MODE"] = "1";
        if (largeFolderTree)
        {
            startInfo.Environment["CADENZA_UI_TEST_LARGE_FOLDER_TREE"] = "1";
        }

        return new UiTestApplication(FlaUI.Core.Application.Launch(startInfo));
    }

    private void ReportMeasurement(
        string metric,
        TimeSpan elapsed,
        FlaUI.Core.Application application)
    {
        long workingSetBytes;

        try
        {
            using var process = Process.GetProcessById(application.ProcessId);
            process.Refresh();
            workingSetBytes = process.WorkingSet64;
        }
        catch (Exception exception)
            when (exception is ArgumentException or InvalidOperationException)
        {
            workingSetBytes = 0;
        }

        output.WriteLine(new PerformanceMeasurement(
            artifactTarget.Variant,
            metric,
            artifactTarget.ExecutablePath,
            elapsed,
            workingSetBytes).ToReportLine());
    }

    private static void OpenNeoclassicalFolderTree(AutomationElement window)
    {
        var navigation = FindByAutomationId(window, "NavigationTree");
        FindTreeItemByText(navigation, "Music").Expand();
        FindTreeItemByText(navigation, "Neoclassical").Expand();
        WaitForText(navigation, "folder tree").Click();
        WaitForAutomationId(window, "FolderTreeTabs");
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

    private static Window GetMainWindow(FlaUI.Core.Application app, UIA3Automation automation)
    {
        return WaitUntilNotNull(() => app.GetMainWindow(automation));
    }

    private static Window WaitForEditorWindow(FlaUI.Core.Application app, UIA3Automation automation)
    {
        return WaitUntilNotNull(() => app.GetAllTopLevelWindows(automation)
            .FirstOrDefault(window => window.Name == "Edit Music"));
    }

    private static AutomationElement FindByAutomationId(AutomationElement root, string automationId)
    {
        return root.FindFirstDescendant(condition => condition.ByAutomationId(automationId))
            ?? throw new InvalidOperationException($"Could not find automation id '{automationId}'.");
    }

    private static AutomationElement WaitForAutomationId(AutomationElement root, string automationId)
    {
        return WaitUntilNotNull(() => FindByAutomationId(root, automationId));
    }

    private static AutomationElement WaitForText(AutomationElement root, string text)
    {
        return WaitUntilNotNull(() => root.FindFirstDescendant(condition => condition.ByText(text)));
    }

    private static Window WaitForWindowTitle(AutomationElement root, string title)
    {
        return WaitUntilNotNull(() => root.FindFirstDescendant(condition => condition.ByName(title))?.AsWindow());
    }

    private static AutomationElement WaitForGridText(AutomationElement window, string text)
    {
        return WaitUntilNotNull(() =>
        {
            var grid = FindByAutomationId(window, "LibraryRowsGrid");
            return grid.FindFirstDescendant(condition => condition.ByText(text));
        });
    }

    private static Button SelectGridTextAndWaitForEditButton(Window window, string text)
    {
        var editButton = FindByAutomationId(window, "EditSelectionButton").AsButton();

        WaitUntil(() =>
        {
            if (editButton.IsEnabled)
            {
                return true;
            }

            window.Focus();
            WaitForGridText(window, text).Click();
            return editButton.IsEnabled;
        });

        return editButton;
    }

    private static bool GridContainsText(AutomationElement window, string text)
    {
        var grid = FindByAutomationId(window, "LibraryRowsGrid");
        return grid.FindAllDescendants(condition => condition.ByText(text)).Length > 0;
    }

    private static bool AutomationIdExists(AutomationElement root, string automationId)
    {
        return root.FindFirstDescendant(condition => condition.ByAutomationId(automationId)) is not null;
    }

    private static bool EditorWindowExists(FlaUI.Core.Application app, UIA3Automation automation)
    {
        return app.GetAllTopLevelWindows(automation).Any(window => window.Name == "Edit Music");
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

    // Owns the measured application process so successive runs begin with a fresh desktop instance.
    private sealed class UiTestApplication : IDisposable
    {
        public UiTestApplication(FlaUI.Core.Application application)
        {
            Application = application;
        }

        public FlaUI.Core.Application Application { get; }

        public void Dispose()
        {
            try
            {
                Application.Close();

                if (Application.HasExited)
                {
                    return;
                }

                var process = Process.GetProcessById(Application.ProcessId);

                if (!process.WaitForExit(2000))
                {
                    Application.Kill();
                }
            }
            finally
            {
                Application.Dispose();
            }
        }
    }
}
