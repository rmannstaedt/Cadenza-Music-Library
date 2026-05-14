using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using FluentAssertions;

namespace MusicLibrary.Tests;

[Collection("WPF UI automation")]
public sealed class Phase2WpfUiAutomationTests
{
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
    public void Navigation_keys_from_navigation_tree_update_view_pane_row_selection()
    {
        using var app = LaunchApplication();
        using var automation = new UIA3Automation();
        var window = GetMainWindow(app.Application, automation);

        WaitForGridText(window, "Concerto for Orchestra");
        FindByAutomationId(window, "Music").Click();
        Keyboard.Press(VirtualKeyShort.DOWN);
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

        FindByAutomationId(window, "EditSelectionButton").AsButton().Invoke();
        WaitForAutomationId(automation.GetDesktop(), "DiscTitleBox").AsTextBox()
            .Text.Should().Be("Bela Bartok");
    }

    private static UiTestApplication LaunchApplication()
    {
        var appPath = Path.Combine(AppContext.BaseDirectory, "MusicLibrary.exe");
        File.Exists(appPath).Should().BeTrue($"the WPF executable should be present at {appPath}");

        var startInfo = new ProcessStartInfo(appPath)
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false
        };
        startInfo.Environment["MUSICLIBRARY_UI_TEST_MODE"] = "1";

        return new UiTestApplication(FlaUI.Core.Application.Launch(startInfo));
    }

    private static Window GetMainWindow(FlaUI.Core.Application app, UIA3Automation automation)
    {
        return WaitUntilNotNull(() => app.GetMainWindow(automation));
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

    private static void WaitUntil(Func<bool> condition)
    {
        var timeout = DateTime.UtcNow.AddSeconds(10);
        Exception? lastException = null;

        while (DateTime.UtcNow < timeout)
        {
            try
            {
                if (condition())
                {
                    return;
                }
            }
            catch (Exception exception)
            {
                lastException = exception;
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException("The expected UI state was not reached.", lastException);
    }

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

[CollectionDefinition("WPF UI automation", DisableParallelization = true)]
public sealed class WpfUiAutomationCollection;
