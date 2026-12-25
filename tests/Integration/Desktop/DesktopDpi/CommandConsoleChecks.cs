using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

internal static class CommandConsoleChecks
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const string Example = "terminal.style.theme = \"Midnight\"";

    internal static void Run(Action<Window, double> setScaling)
    {
        foreach (var scale in new[] { 1.0, 2.0 }) EmptyWindow(setScaling, scale);
        NamesAndPaneScope();
        ResultIsInView(setScaling);
    }

    private static void ResultIsInView(Action<Window, double> setScaling)
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 740, Height = 440 };
        try
        {
            window.Show();
            setScaling(window, 1);
            Attach(window);
            Open(window);
            var panel = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
            var output = Named<TextBlock>(panel, "CommandsOutput");
            Check(AutomationProperties.GetLiveSetting(output) == AutomationLiveSetting.Polite,
                "A screen reader hears the result.");
            Type(window, Named<TextBox>(panel, "CommandsInput"), "terminal.");
            var results = output.FindAncestorOfType<ScrollViewer>()!;
            Click(window, panel, "PreviewCommand");
            results.ScrollToEnd();
            VisualConsistencyChecks.Flush(window);
            Check(results.Offset.Y > 0, "A result above a full suggestion list makes this window scroll.");
            // The same text again: the line does not change, and still has to come into view.
            Click(window, panel, "PreviewCommand");
            Check(output.IsEffectivelyVisible && output.Text == "Expected a command name." && results.Offset.Y == 0,
                $"The result is above the visible area: {results.Offset} {output.Text}");
        }
        finally
        {
            StatusBarChecks.Detach(window);
            window.Close();
        }
    }

    private static void EmptyWindow(Action<Window, double> setScaling, double scale)
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 740, Height = 440 };
        try
        {
            window.Show();
            setScaling(window, scale);
            var previous = Theme(window);
            Check(previous != "Midnight", "The example must change the theme, so the window starts with another one.");
            Open(window);
            var panel = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
            var input = Named<TextBox>(panel, "CommandsInput");
            var output = Named<TextBlock>(panel, "CommandsOutput");
            Check(panel.IsVisible && input.IsFocused, "Ctrl+Shift+Space opens the console with the keys.");
            Check(Texts(panel).Contains("AL command console · Window"), "The heading names the console and its target.");
            Check(output.Text == "Change a window or pane setting by typing it. Example: " + Example &&
                input.Watermark == Example, $"The console says what it is for: {output.Text}");
            Check(Named<TextBlock>(window, "WorkspaceInputTarget") is { IsEffectivelyVisible: true } destination &&
                destination.Text == "Keys go to the AL command console", "The status bar names the console.");
            var bar = window.GetVisualDescendants().OfType<StatusBarView>().Single();
            Check(!bar.GetVisualDescendants().OfType<Button>().Any(button =>
                    WorkspaceButtonStyle.GetCaption(button.Content) is "Terminal" or "Commands"),
                "The status bar has no Terminal and no Commands button.");
            HintIsReadable(window, panel, output, input);
            Capture(window, scale, "console-empty");

            Type(window, input, "terminal.");
            Check(Named<ListBox>(panel, "CommandsSuggestions") is { IsEffectivelyVisible: true, ItemCount: > 0 },
                "A part of a name lists suggestions.");
            Check(!output.IsVisible, "While a name is typed no empty line stands above the list.");
            Capture(window, scale, "console-suggestions");

            foreach (var (text, error) in new[]
            {
                ("nothing.like.this", "Unknown command."), ("terminal..style", "Expected a command name."),
                ("terminal.view.split = 1", "This command takes no value.")
            })
            {
                Type(window, input, text);
                Click(window, panel, "PreviewCommand");
                Check(output.Text == error, $"{text}: {output.Text}");
            }

            Type(window, input, Example);
            Click(window, panel, "PreviewCommand");
            Check(output.Text == "Set terminal.style.theme to Midnight" &&
                Named<Button>(panel, "ExecuteCommand").IsEnabled, $"The example runs without a terminal: {output.Text}");
            Click(window, panel, "ExecuteCommand");
            Check(Theme(window) == "Midnight" && output.Text == Example, $"The example changes the theme: {output.Text}");
            Capture(window, scale, "console-result");
            Type(window, input, $"terminal.style.theme = \"{previous}\"");
            Click(window, panel, "PreviewCommand");
            Click(window, panel, "ExecuteCommand");

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            VisualConsistencyChecks.Flush(window);
            Check(!panel.IsVisible, "Esc closes the console.");
        }
        finally { window.Close(); }
    }

    private static void NamesAndPaneScope()
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            var palette = new PaletteState();
            palette.Open((IEnumerable<WorkspaceCommand>)typeof(TerminalWindow).GetMethod("Commands", Members)!
                .Invoke(window, null)!);
            string[] Found(string query)
            {
                palette.Filter(query);
                return palette.Results.Select(command => command.Title).ToArray();
            }
            Check(Found("AL command console") is ["AL command console"], "The name of the console finds only the console.");
            Check(Found("commands").Contains("AL command console"), "The word commands finds the console.");
            foreach (var query in new[] { "configure", "palette shortcuts", "keyboard shortcuts" })
                Check(Found(query).Contains("Change keyboard shortcuts…"), $"{query} finds the shortcut editor.");
            Check(KeyboardCatalog.Describe(ShortcutSelection.From(DesktopPreferences.Default))
                    .Contains("AL command console (Application)\tCtrl+Shift+Space", StringComparison.Ordinal),
                "Settings, Keyboard names the console.");

            Attach(window);
            Open(window);
            var panel = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
            Check(Texts(panel).Any(text =>
                    text.StartsWith("AL command console · Window and active pane · ", StringComparison.Ordinal)),
                "With a terminal the heading names the pane too.");
        }
        finally
        {
            StatusBarChecks.Detach(window);
            window.Close();
        }
    }

    private static void Attach(TerminalWindow window)
    {
        StatusBarChecks.Attach(window, new SessionInfo(Guid.NewGuid(), "pwsh", 13001, 1, 1, true, false));
        typeof(TerminalWindow).GetMethod("Refresh", Members, System.Type.EmptyTypes)!.Invoke(window, null);
        VisualConsistencyChecks.Flush(window);
    }

    private static void HintIsReadable(Window window, CommandsPanel panel, TextBlock hint, TextBox input)
    {
        var view = hint.FindAncestorOfType<ScrollViewer>()!;
        var top = hint.TranslatePoint(default, view)!.Value;
        Check(top.Y >= 0 && top.Y + hint.Bounds.Height <= view.Viewport.Height && hint.Bounds.Height > 0 &&
            top.X >= 0 && top.X + hint.Bounds.Width <= view.Viewport.Width,
            $"The hint is clipped: {top} {hint.Bounds} in {view.Viewport}");
        var list = Named<ListBox>(panel, "CommandsSuggestions");
        Check(top.Y < list.TranslatePoint(default, view)!.Value.Y, "The hint is under the heading, before the list.");
        var entry = input.TranslatePoint(default, panel)!.Value;
        Check(entry.Y >= 0 && entry.Y + input.Bounds.Height <= panel.Bounds.Height &&
            panel.TranslatePoint(default, window)!.Value.Y >= 0, "The input left the panel.");
    }

    private static string Theme(TerminalWindow window) => ((TerminalTheme)typeof(TerminalWindow)
        .GetProperty("committedTheme", Members)!.GetValue(window)!).Name;

    private static void Open(Window window)
    {
        const RawInputModifiers chord = RawInputModifiers.Control | RawInputModifiers.Shift;
        window.KeyPress(Key.Space, chord, PhysicalKey.Space, " ");
        window.KeyRelease(Key.Space, chord, PhysicalKey.Space, " ");
        VisualConsistencyChecks.Flush(window);
    }

    private static void Type(Window window, TextBox input, string text)
    {
        input.Text = text;
        // The panel reads a new text on the next turn of the dispatcher.
        VisualConsistencyChecks.Flush(window);
    }

    private static void Click(Window window, Control root, string name)
    {
        Named<Button>(root, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VisualConsistencyChecks.Flush(window);
    }

    private static void Capture(Window window, double scale, string view) => VisualConsistencyChecks.Capture(window,
        TerminalTheme.All.Single(theme => theme.Name == Theme((TerminalWindow)window)), scale, view);

    private static IEnumerable<string> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? "");

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
