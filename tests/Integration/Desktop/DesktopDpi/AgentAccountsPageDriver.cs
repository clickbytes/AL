using System.Diagnostics;
using System.Reflection;
using AL.Agents;
using AL.Desktop;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>What the checks of the accounts page read and do with it, and what they share.</summary>
internal static class AgentAccountsPageDriver
{
    // What a check says when the focus is not where the keyboard left it.
    internal static FocusTrace FocusChanges = null!;

    // While set, the start finds no program on this computer.
    internal static bool NoProgram;

    // The page keeps the search it was opened with, so the search asks this field for other accounts.
    internal static Func<IReadOnlyList<AgentProfile>, AgentDiscovery>? FirstUse;

    internal static AgentAccountsView OpenPage(TerminalWindow window)
    {
        Flush(window);
        var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        open.GetAwaiter().GetResult();
        Flush(window);
        var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
        settings.NavigateTo(new("agents"));
        var page = settings.AgentAccounts;
        Wait(window, () => Rows(page).Length == 2 && Find<Button>(page, "AgentAttach").IsEffectivelyEnabled, "Accounts did not load.");
        return page;
    }

    internal static T Part<T>(AgentAccountRowView row, string prefix) where T : Control =>
        Find<T>(row, prefix + row.Row.Profile.Id.ToString("N"));

    /// <summary>The caption of the main button, or null when the row has none.</summary>
    internal static string? MainCaption(AgentAccountRowView row) => Part<Button>(row, "AgentMain_") is { IsVisible: true } button
        ? WorkspaceButtonStyle.GetCaption(button.Content) : null;

    internal static MenuFlyout Menu(AgentAccountRowView row) =>
        (MenuFlyout)FlyoutBase.GetAttachedFlyout(Part<Button>(row, "AgentMore_"))!;

    internal static MenuItem[] Items(AgentAccountRowView row) => [.. Menu(row).Items.OfType<MenuItem>()];

    internal static void ChooseByKeyboard(Window window, AgentAccountRowView row, string name)
    {
        Part<Button>(row, "AgentMore_").Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        var item = Items(row).Single(entry => entry.Name == name);
        // Keys that arrive before the menu is shown are lost.
        Wait(window, () => Menu(row).IsOpen && item.IsEffectivelyVisible, "The menu did not open for " + name);
        for (var step = 0; step < 12 && !item.IsFocused; step++) Press(window, Key.Down, PhysicalKey.ArrowDown);
        if (!item.IsFocused)
            throw new InvalidOperationException($"The keyboard did not reach {name}: menu open {Menu(row).IsOpen}, " +
                $"enabled {item.IsEffectivelyEnabled}, focus on {Focused(window)?.GetType().Name} {Focused(window)?.Name}");
        Press(window, Key.Enter, PhysicalKey.Enter);
    }

    internal static void Choose(Window window, AgentAccountRowView row, string name)
    {
        Click(window, Part<Button>(row, "AgentMore_"));
        var item = Items(row).Single(entry => entry.Name == name);
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Menu(row).Hide();
        Flush(window);
    }

    internal static string State(AgentAccountRowView row) =>
        Find<TextBlock>(row, "AgentSignInState_" + row.Row.Profile.Id.ToString("N")).Text ?? "";

    internal static void ExpectInBounds(Window window, AgentAccountsView page, double scale)
    {
        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().Single(view => view.Name == "SettingsScroll");
        foreach (var control in page.GetVisualDescendants().OfType<Control>().Where(control =>
            control is Button or TextBox or ComboBox or TextBlock && control.IsEffectivelyVisible))
        {
            var position = control.TranslatePoint(default, scroll)!.Value;
            if (control.Bounds.Width <= 0 || control.Bounds.Height <= 0 || position.X < -1 ||
                position.X + control.Bounds.Width > scroll.Viewport.Width + 1)
                throw new InvalidOperationException(
                    $"Clipped {control.Name ?? control.GetType().Name} at {scale}, width {window.Width}: {position} {control.Bounds}");
        }
    }

    internal static void ExpectNames(AgentAccountsView page)
    {
        foreach (var control in page.GetVisualDescendants().OfType<Control>().Where(control =>
            control is Button or TextBox or ComboBox && control.IsEffectivelyVisible && control.TemplatedParent is null))
            if (string.IsNullOrWhiteSpace(AutomationProperties.GetName(control)))
                throw new InvalidOperationException("No accessible name: " + control.Name);
    }

    internal static AgentAccountRowView[] Rows(AgentAccountsView page) =>
        page.GetVisualDescendants().OfType<AgentAccountRowView>().ToArray();

    internal static string[] Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? "").ToArray();

    internal static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    internal static Control? Focused(Window window) => window.FocusManager?.GetFocusedElement() as Control;

    internal static void Click(Window window, Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Flush(window);
    }

    internal static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, "");
        window.KeyRelease(key, RawInputModifiers.None, physical, "");
        Flush(window);
    }

    internal static void Type(Window window, string text)
    {
        window.KeyTextInput(text);
        Flush(window);
    }

    internal static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    internal static void Wait(Window window, Func<bool> condition, string failure) => Wait(window, condition, () => failure);

    internal static void Wait(Window window, Func<bool> condition, Func<string> failure)
    {
        var timer = Stopwatch.StartNew();
        while (true)
        {
            Flush(window);
            if (condition()) return;
            if (timer.Elapsed > TimeSpan.FromSeconds(10)) throw new InvalidOperationException(failure() + FocusChanges.Describe(window));
            Thread.Sleep(5);
        }
    }
}
