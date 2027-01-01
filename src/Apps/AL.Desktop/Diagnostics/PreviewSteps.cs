using AL.Commands;
using AL.Session.Contracts;
using AL.Workspaces;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static class PreviewSteps
{
    internal static void Press(TerminalWindow window, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        // Home has no terminal in the window, and then the window takes the keys.
        (window.Terminal.GetVisualRoot() is null ? (Control)window : window.Terminal).RaiseEvent(
            new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });

    /// <summary>The tab of the screen that shows now; a screen keeps the name of its tab.</summary>
    internal static string ShownScreen(TerminalWindow window) => Named<Border>(window, "ActiveScreenTab")
        .GetVisualDescendants().OfType<Button>()
        .Single(button => button.Name?.StartsWith("WorkspaceScreen_", StringComparison.Ordinal) == true).Name!;

    internal static T Named<T>(Control parent, string name) where T : Control =>
        parent.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
            ?? throw new InvalidOperationException($"Missing {typeof(T).Name} {name} under {parent.Name}.");

    internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    internal static void Capture(Window window, string path)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height),
            new Vector(96, 96));
        bitmap.Render(window);
        using var output = new FileStream(path, FileMode.CreateNew);
        bitmap.Save(output);
    }

    internal static CommandsPanel OpenCommands(TerminalWindow window)
    {
        Press(window, Key.Space, KeyModifiers.Control | KeyModifiers.Shift);
        var commands = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
        if (!commands.IsVisible) throw new InvalidOperationException("Commands panel did not open.");
        return commands;
    }

    // A right click on a terminal opens the menu of its pane.
    internal static ContextMenu OpenPaneMenu(TerminalView terminal)
    {
        var menu = terminal.FindAncestorOfType<Pane>()?.ContextMenu ??
            throw new InvalidOperationException("The terminal is not in a pane with a menu.");
        terminal.RaiseEvent(new ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent });
        return menu;
    }

    internal static async Task KeepBusyAsync(SessionController controller, TerminalView terminal, Guid session,
        TimeSpan budget)
    {
        await terminal.DispatchInputAsync("ping -t 127.0.0.1\r");
        await UntilIdleAsync(controller, session, false, budget);
    }

    internal static async Task UntilIdleAsync(SessionController controller, Guid session, bool expected, TimeSpan budget)
    {
        var watch = Stopwatch.StartNew();
        bool? idle;
        while ((idle = await controller.ReadIdleAsync(session)) != expected)
        {
            if (watch.Elapsed > budget)
            {
                var prompts = await controller.ReadPromptsAsync();
                throw new TimeoutException($"Prompts {string.Join(',', prompts?.Rows ?? [])} history {prompts?.History} " +
                    $"cursor {controller.Frame?.CursorRow}. Idle is {idle?.ToString() ?? "unknown"}, expected {expected}. Screen: " +
                    string.Join(" | ", controller.Frame?.Runs.Select(run => $"{run.Row}:{run.Text.TrimEnd()}") ?? []) +
                    $" cursor {controller.Frame?.CursorRow}");
            }
            await Task.Delay(50);
        }
    }

    internal static async Task WaitAsync(Func<bool> ready, TimeSpan budget)
    {
        using var timeout = new CancellationTokenSource(budget);
        while (!ready()) await Task.Delay(20, timeout.Token);
    }

    internal static async Task PreviewCommandAsync(CommandsPanel commands, string text, string expected, bool valid, TimeSpan budget)
    {
        Named<TextBox>(commands, "CommandsInput").Text = text;
        var preview = Named<Button>(commands, "PreviewCommand");
        await WaitAsync(() => preview.IsEnabled, budget);
        Click(preview);
        var output = Named<TextBlock>(commands, "CommandsOutput");
        if (output.Text != expected || Named<Button>(commands, "ExecuteCommand").IsEnabled != valid)
            throw new InvalidOperationException($"Unexpected preview for {text}: {output.Text}");
    }

    internal static async Task RunCommandAsync(CommandsPanel commands, string text, string preview, string result, TimeSpan budget)
    {
        await PreviewCommandAsync(commands, text, preview, true, budget);
        Click(Named<Button>(commands, "ExecuteCommand"));
        await WaitAsync(() => Named<TextBlock>(commands, "CommandsOutput").Text == result, budget);
    }

    internal static Task ReadStyleAsync(CommandsPanel commands, string id, string value, TimeSpan budget) =>
        RunCommandAsync(commands, id, $"Read {id}", $"{id} = {value}", budget);
}
