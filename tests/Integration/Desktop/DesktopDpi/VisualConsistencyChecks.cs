using System.Diagnostics;
using System.Reflection;
using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class VisualConsistencyChecks
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static Task RunAsync(Action<Window, double> setScaling)
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            Flush(window);
            if (!window.GetVisualDescendants().OfType<TextBlock>()
                    .Any(label => label.Name == "WorkspaceInputTarget" && label.Text == "No terminal"))
                throw new InvalidOperationException("The empty workspace must identify its unattached terminal.");
            var tools = (WorkspaceToolHost)typeof(TerminalWindow).GetField("tools", Members)!.GetValue(window)!;
            foreach (var theme in TerminalTheme.All)
            {
                SetTheme(window, theme);
                var scales = theme.Name is "Carbon" or "Paper" or "Contrast"
                    ? new[] { 1.0, 1.25, 1.5, 2.0 } : new[] { 1.0, 2.0 };
                foreach (var scale in scales)
                {
                    setScaling(window, scale);
                    Flush(window);
                    ExpectSquare(window, "workspace");
                    foreach (var page in ToolPageCatalog.All.Select(entry => entry.Name))
                    {
                        Complete(window, tools.OpenAsync(page), $"the {page} page to open");
                        Flush(window);
                        ExpectFrame(tools, page);
                        var content = tools.GetVisualDescendants().OfType<Control>().First(control => ReferenceEquals(control, tools.Child));
                        ExpectSquare(content, page);
                        ExpectVariants(content, page);
                        ExpectFieldSizes(content, page);
                        if (page == "Settings") Capture(window, theme, scale, "settings");
                    }
                    ExpectSelection(window, tools, "Sessions", "FullSessionList", theme);
                    Capture(window, theme, scale, "sessions");
                    ExpectFieldSizes(tools, "Sessions");
                    tools.ReturnToTerminal();
                    var host = AlDialogHost.For(window);
                    _ = WorkspaceSnapshotDialog.NameAsync(new WindowDialogs(window, () => theme), "Rename session", "Session name", "Rename", "Development");
                    Flush(window);
                    var dialog = host.Surface ?? throw new InvalidOperationException("Rename overlay did not open.");
                    ExpectSquare(dialog, "rename dialog");
                    ExpectVariants(dialog, "rename dialog");
                    ExpectMainAction(dialog, "rename dialog");
                    ExpectFieldSizes(dialog, "rename dialog");
                    Capture(window, theme, scale, "rename");
                    host.Cancel();
                    _ = ConfirmationDialog.ShowAsync(window, theme, "End terminal", "Stop the shell process?", "End terminal", ConfirmationKind.Destructive);
                    Flush(window);
                    ExpectMainAction(host.Surface!, "end terminal dialog");
                    Capture(window, theme, scale, "end-terminal");
                    host.Cancel();
                }
            }
            Complete(window, window.OpenSessionRecoveryAsync(), "the recovery section to open");
            Flush(window);
            ExpectVariants(tools, "recovery section");
            tools.ReturnToTerminal();
        }
        finally { window.Close(); }
        Console.WriteLine("PASS square workspace and overlays, button variants and themed selection in eight themes");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Runs the window until the task ends. A check that awaits it instead waits for a dispatcher that nothing runs.
    /// </summary>
    internal static void Complete(Window window, Task task, string waited)
    {
        var limit = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (limit.Elapsed > TimeSpan.FromSeconds(20))
                throw new InvalidOperationException($"Timed out waiting for {waited}.");
            Flush(window);
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }

    internal static void SetTheme(TerminalWindow window, TerminalTheme theme) =>
        typeof(TerminalWindow).GetMethod("CommitTheme", Members)!.Invoke(window, [theme]);

    internal static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    internal static void Capture(Window window, TerminalTheme theme, double scale, string view)
    {
        if (Environment.GetEnvironmentVariable("AL_PALETTE_EVIDENCE") is not { Length: > 0 } directory) return;
        var folder = Directory.CreateDirectory(Path.Combine(directory, "visual-consistency")).FullName;
        var size = new PixelSize((int)(window.ClientSize.Width * scale), (int)(window.ClientSize.Height * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(scale * 96, scale * 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(folder, $"{theme.Name}-{scale * 100:0}-{view}.png"));
    }

    private static void ExpectFrame(WorkspaceToolHost tools, string page)
    {
        var frame = tools.GetVisualDescendants().OfType<ToolPage>().SingleOrDefault()
            ?? throw new InvalidOperationException($"{page} is not a tool page.");
        var headings = frame.GetVisualDescendants().OfType<TextBlock>()
            .Where(block => block.FontSize == WorkspaceStyle.PageHeadingSize).ToArray();
        if (headings.Length != 1 || headings[0].Text != page || !headings[0].IsEffectivelyVisible)
            throw new InvalidOperationException($"{page} does not show one page heading.");
    }

    private static void ExpectSquare(Control root, string context)
    {
        foreach (var visual in root.GetVisualDescendants().Prepend(root))
        {
            // A scrollbar's thumb retains its Fluent affordance.
            if (!visual.IsEffectivelyVisible || visual.GetVisualAncestors().Any(ancestor => ancestor is Avalonia.Controls.Primitives.ScrollBar))
                continue;
            var radius = visual switch
            {
                Border border => border.CornerRadius,
                TemplatedControl control => control.CornerRadius,
                ContentPresenter presenter => presenter.CornerRadius,
                _ => default
            };
            if (radius != new CornerRadius(0))
                throw new InvalidOperationException($"{context}: {visual.GetType().Name} has a nonzero radius {radius}.");
        }
    }

    private static void ExpectVariants(Control root, string context)
    {
        // Check boxes, switches and scroll arrows have separate control templates.
        foreach (var button in root.GetVisualDescendants().OfType<Button>()
                     .Where(button => button.IsEffectivelyVisible && button is not (ToggleButton or RepeatButton)))
            if (button.GetValue(WorkspaceButtonStyle.VariantProperty) is null)
                throw new InvalidOperationException($"{context}: {button.Name ?? button.Content?.ToString()} has no button variant.");
    }

    internal static void ExpectMainAction(Control dialog, string context)
    {
        var main = dialog.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible)
            .Count(button => button.GetValue(WorkspaceButtonStyle.VariantProperty)
                is WorkspaceButtonVariant.Primary or WorkspaceButtonVariant.Danger);
        if (main != 1) throw new InvalidOperationException($"{context}: {main} main actions instead of one.");
    }

    /// <summary>Fields have one height and text size in Settings, dialogs and tool pages.</summary>
    internal static void ExpectFieldSizes(Control root, string context)
    {
        // The text part of a number or an editable list belongs to that field and is not measured on its own.
        foreach (var field in root.GetVisualDescendants().OfType<TemplatedControl>().Where(field =>
                     field.IsEffectivelyVisible && field is ComboBox or NumericUpDown or TextBox { AcceptsReturn: false } &&
                     field.TemplatedParent is not (NumericUpDown or ComboBox)))
            if (Math.Abs(field.Bounds.Height - WorkspaceStyle.FieldHeight) > 0.5 || field.FontSize != WorkspaceStyle.FontSize)
                throw new InvalidOperationException(
                    $"{context}: {field.GetType().Name} {field.Name} is {field.Bounds.Height} high with text size {field.FontSize}.");
    }

    private static void ExpectSelection(Window window, WorkspaceToolHost tools, string page, string listName, TerminalTheme theme)
    {
        tools.Open(page);
        Flush(window);
        // The rows are stand-ins, so a page without saved entries shows its list for them.
        tools.GetVisualDescendants().OfType<ToolPage>().Single().ShowEmpty(null);
        var list = tools.GetVisualDescendants().OfType<ListBox>().Single(candidate => candidate.Name == listName);
        list.ItemTemplate = null;
        list.ItemsSource = new[] { "Development", "Release" };
        list.SelectedIndex = 0;
        list.IsEnabled = true;
        window.UpdateLayout();
        var selected = list.GetVisualDescendants().OfType<ListBoxItem>().Single(item => item.IsSelected);
        var backgrounds = selected.GetVisualDescendants().OfType<ContentPresenter>().Select(presenter => presenter.Background)
            .Concat(selected.GetVisualDescendants().OfType<Border>().Select(border => border.Background));
        var expected = new ThemeColors(theme).Selected;
        if (!backgrounds.OfType<ISolidColorBrush>().Any(brush => brush.Color == expected))
            throw new InvalidOperationException($"{page} row did not use {theme.Name}'s Selected color {expected}.");
    }
}
