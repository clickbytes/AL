using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia.Media.Imaging;
using SkiaSharp;

internal static class PaneFocusChecks
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(Action<Window, double> setScaling)
    {
        var first = new SessionInfo(Guid.NewGuid(), "pwsh", 12001, 1, 1, true, false);
        CheckResourceHeaderWidths(first);
        var second = new SessionInfo(Guid.NewGuid(), "pwsh", 12002, 1, 1, true, false);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            var state = (WindowPaneState)typeof(TerminalWindow).GetField("paneState", Members)!.GetValue(window)!;
            SetCurrent(window.Controller, first);
            window.RefreshInventory([first], first, connected: true);
            var screen = state.DisplayedScreen ?? throw new InvalidOperationException("No screen for primary pane.");
            var primary = new WorkspacePane(screen, first.Id);
            var other = new WorkspacePane(Guid.NewGuid(), second.Id);
            if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, primary, other),
                    primary.PaneId, out var layout))
                throw new InvalidOperationException("Invalid split fixture.");
            var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", Members)!.CreateDelegate<Action<Guid>>(window);
            var split = new Pane(other, activate, TerminalTheme.Carbon, window.InputScopes, ConnectedFixture.Agents);
            state.Views.Add(other.PaneId, split);
            SetCurrent(split.Controller, second);
            typeof(TerminalWindow).GetMethod("ShowPaneLayout", Members)!.Invoke(window, [layout]);
            VisualConsistencyChecks.Flush(window);
            var outline = window.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "PrimaryPaneOutline");
            if (split.Header.DisplayName != "PowerShell 7 · 2")
                throw new InvalidOperationException("The split header must distinguish duplicate shell names.");
            typeof(TerminalWindow).GetMethod("FocusPane", Members)!.Invoke(window, [other.PaneId]);
            split.Controller.Changed += typeof(TerminalWindow).GetMethod("RefreshActivePane", Members)!
                .CreateDelegate<Action>(window);
            window.Activate();
            UiFailureReporter.Post([window]);
            if (window.Notices.Current is not { Severity: NoticeSeverity.Failure, Action.Label: "Open log folder" } failure ||
                failure.Text != UiFailureReporter.Status)
                throw new InvalidOperationException("An action failure was not displayed with the split pane active.");
            foreach (var theme in TerminalTheme.All)
            {
                VisualConsistencyChecks.SetTheme(window, theme);
                var scales = theme.Name is "Carbon" or "Paper" or "Contrast"
                    ? new[] { 1.0, 1.25, 1.5, 2.0 } : new[] { 1.0, 2.0 };
                foreach (var scale in scales)
                {
                    setScaling(window, scale);
                    typeof(TerminalWindow).GetMethod("FocusPane", Members)!.Invoke(window, [primary.PaneId]);
                    Check(window.Terminal, outline, split, theme);
                    VisualConsistencyChecks.Capture(window, theme, scale, "focus-primary");
                    Press(Key.Right, PhysicalKey.ArrowRight);
                    Check(split.Terminal, split, outline, theme);
                    VisualConsistencyChecks.Capture(window, theme, scale, "focus-split");
                    if (theme.Name is "Carbon" or "Paper" or "Contrast")
                    {
                        const RawInputModifiers paletteKeys = RawInputModifiers.Control | RawInputModifiers.Shift;
                        window.KeyPress(Key.P, paletteKeys, PhysicalKey.P, "");
                        window.KeyRelease(Key.P, paletteKeys, PhysicalKey.P, "");
                        VisualConsistencyChecks.Flush(window);
                        var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
                        if (!palette.IsVisible) throw new InvalidOperationException("Split pane palette did not open.");
                        if (FocusMark(split).IsEffectivelyVisible || FocusMark(outline).IsEffectivelyVisible)
                            throw new InvalidOperationException("The terminal still claimed the palette's keyboard focus.");
                        if (scale is 1.25 or 1.5) CheckPalettePixels(window, palette, scale);
                        VisualConsistencyChecks.Capture(window, theme, scale, "split-palette");
                        CheckPaletteEdges(window, palette);
                        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
                        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
                        VisualConsistencyChecks.Flush(window);
                        Check(split.Terminal, split, outline, theme);
                    }
                    Press(Key.Left, PhysicalKey.ArrowLeft);
                    Check(window.Terminal, outline, split, theme);
                }
            }
            var bindings = (Dictionary<Guid, WorkspacePaneSnapshot>)typeof(TerminalWindow)
                .GetProperty("restoredPaneBindings", Members)!.GetValue(window)!;
            bindings.Add(other.PaneId, new WorkspacePaneSnapshot(other.PaneId, "pwsh"));
            SetCurrent(split.Controller, null);
            split.SetPlaceholder("PowerShell 7", WorkspaceRestoreStatus.Interrupted);
            typeof(TerminalWindow).GetMethod("ShowPaneLayout", Members)!.Invoke(window, [layout]);
            VisualConsistencyChecks.Flush(window);
            if (!split.Header.GetVisualDescendants().OfType<TextBlock>()
                    .Any(label => label.Text?.Contains("Interrupted", StringComparison.Ordinal) == true))
                throw new InvalidOperationException("The saved profile obscured the interrupted terminal status.");

            void Press(Key key, PhysicalKey physical)
            {
                const RawInputModifiers modifiers = RawInputModifiers.Alt;
                window.KeyPress(key, modifiers, physical, "");
                window.KeyRelease(key, modifiers, physical, "");
                VisualConsistencyChecks.Flush(window);
            }
        }
        finally { window.Close(); }
        Console.WriteLine("PASS primary and split pane keyboard focus at 100% and 200% in eight themes");
    }

    private static void CheckPalettePixels(Window window, CommandPalette palette, double scale)
    {
        var card = (Border)palette.Child!;
        var corner = card.TranslatePoint(new Point(card.Bounds.Width, card.Bounds.Height / 2), window)!.Value;
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)(window.ClientSize.Width * scale),
            (int)(window.ClientSize.Height * scale)), new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        using var stream = new MemoryStream();
        bitmap.Save(stream);
        stream.Position = 0;
        using var pixels = SKBitmap.Decode(stream);
        var y = (int)(corner.Y * scale);
        // Both pixels are in the same empty terminal pane, beyond the card and its shadow.
        if (pixels.GetPixel((int)((corner.X + 32) * scale), y) != pixels.GetPixel(pixels.Width - 8, y))
            throw new InvalidOperationException($"Palette content painted outside the card at {scale:P0} DPI.");
    }

    private static void CheckPaletteEdges(Window window, CommandPalette palette)
    {
        var edges = palette.GetVisualDescendants().OfType<ScrollEdgeShadows>().Single();
        var list = palette.GetVisualDescendants().OfType<ListBox>().Single(box => box.Name == "PaletteResults");
        palette.Open(Enumerable.Range(1, 30).Select(index =>
            new WorkspaceCommand($"Edge check {index:00}", "", () => Task.CompletedTask)));
        VisualConsistencyChecks.Flush(window);
        edges.Refresh();
        if (edges.TopVisible || !edges.BottomVisible)
            throw new InvalidOperationException("A long palette list must show only the bottom edge shadow at its top.");
        list.ScrollIntoView(list.ItemCount - 1);
        VisualConsistencyChecks.Flush(window);
        edges.Refresh();
        if (!edges.TopVisible || edges.BottomVisible)
            throw new InvalidOperationException("A long palette list must show only the top edge shadow at its end.");
    }

    private static void CheckResourceHeaderWidths(SessionInfo session)
    {
        var existing = new SessionController();
        SetCurrent(existing, session);
        var header = new PaneHeader(ConnectedFixture.Agents) { Width = 250 };
        header.SetTheme(TerminalTheme.Carbon);
        header.BindResources(_ => { });
        header.BindTools(_ => Task.CompletedTask, (_, _) => { }, () => Task.CompletedTask);
        header.Update(existing, active: true);
        header.UpdateResources(ResourceHeaderMode.ValuesAndCharts, []);
        var window = new Window { Width = 600, Height = 140, Content = header };
        window.Show();
        try
        {
            foreach (var (width, expected) in new[] { (250, 0), (450, 0), (470, 1), (530, 1), (550, 2), (600, 2) })
            {
                header.Width = width;
                VisualConsistencyChecks.Flush(window);
                var readings = header.GetVisualDescendants().OfType<ResourceHeaderView>().SingleOrDefault();
                var actual = readings is null ? 0
                    : readings.Children.OfType<FooterSparkline>().Any(chart => chart.IsEffectivelyVisible) ? 2 : 1;
                if (actual != expected)
                    throw new InvalidOperationException($"Unexpected resource header display at width {width}: {actual}.");
            }
        }
        finally
        {
            window.Close();
            SetCurrent(existing, null);
            existing.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static void SetCurrent(SessionController controller, SessionInfo? session)
    {
        var attachment = typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
        attachment.GetType().GetProperty("Current", Members)!.SetValue(attachment, session);
    }

    private static Border FocusMark(Border pane) => pane.GetVisualDescendants().OfType<Border>()
        .Single(mark => mark.Name == "PaneKeyboardFocus");

    private static void Check(TerminalView terminal, Border active, Border inactive, TerminalTheme theme)
    {
        var colors = new ThemeColors(theme);
        if (!FocusMark(active).IsEffectivelyVisible || FocusMark(inactive).IsEffectivelyVisible)
            throw new InvalidOperationException($"Keyboard focus must mark exactly the active terminal in {theme.Name}.");
        if (!terminal.IsFocused || !terminal.IsEffectivelyVisible || active.BorderThickness != new Avalonia.Thickness(1) ||
            active.BorderBrush is not ISolidColorBrush brush || brush.Color != colors.Focus ||
            inactive.BorderBrush is not ISolidColorBrush otherBrush || otherBrush.Color == colors.Focus ||
            ThemeColors.Contrast(brush.Color, Color.Parse(theme.Background)) < 3 || ThemeColors.Contrast(brush.Color, colors.Surface) < 3)
            throw new InvalidOperationException($"Unexpected pane focus or outline in {theme.Name}.");
    }
}
