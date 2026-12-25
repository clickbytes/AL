using AL.Desktop;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class GlyphButtonChecks
{
    internal static void Run(Action<Window, double> setScaling)
    {
        foreach (var (id, icon) in new[]
        {
            ("terminal.observeBelow", WorkspaceIcon.Eye),
            ("terminal.end", WorkspaceIcon.Stop),
            ("pane.close", WorkspaceIcon.Close),
            ("pane.background", WorkspaceIcon.Background),
            ("archive.delete", WorkspaceIcon.Trash),
            ("pane.split.down", WorkspaceIcon.SplitDown)
        })
            if (CommandPalette.CommandIcon(new WorkspaceCommand("Translated command", "", () => Task.CompletedTask, Id: id)) != icon)
                throw new InvalidOperationException($"Palette glyph depends on the caption for {id}.");

        var window = new Window { Width = 420, Height = 200 };
        try
        {
            foreach (var theme in TerminalTheme.All)
            {
                var button = WorkspaceButtonStyle.CreateThemed("Refresh", WorkspaceButtonVariant.Secondary, theme);
                WorkspaceButtonStyle.SetIcon(button, WorkspaceIcon.Refresh);
                OperationButtonState.ReserveWidth(button, "Refreshing hosts…");
                window.Content = new StackPanel { Children = { button } };
                if (!window.IsVisible) window.Show();
                foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
                {
                    setScaling(window, scale);
                    Flush();
                    var size = button.Bounds.Size;
                    var content = button.Content;
                    RequireLabel("Refresh");
                    using (OperationButtonState.Begin(button, "Refreshing hosts…"))
                    {
                        button.IsEnabled = false;
                        Flush();
                        RequireLabel("Refreshing hosts…");
                        if (button.Bounds.Size != size ||
                            AutomationProperties.GetName(button) != "Refreshing hosts…")
                            throw new InvalidOperationException("Busy glyph button lost its size or accessible name.");
                    }
                    button.IsEnabled = true;
                    Flush();
                    RequireLabel("Refresh");
                    if (button.Bounds.Size != size || !ReferenceEquals(button.Content, content))
                        throw new InvalidOperationException("Glyph button did not restore its idle content.");
                }

                void RequireLabel(string expected)
                {
                    var label = button.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(label => label.Text == expected);
                    if (label is null ||
                        !button.GetVisualDescendants().Any(control => control.GetType().Name == "LineIcon"))
                        throw new InvalidOperationException($"Missing glyph or caption for {expected} in {theme.Name}.");
                    var natural = new TextBlock { Text = expected, FontFamily = label.FontFamily, FontSize = label.FontSize };
                    natural.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    if (label.Bounds.Width < natural.DesiredSize.Width - 1)
                        throw new InvalidOperationException($"Clipped glyph caption {expected} in {theme.Name} at {window.RenderScaling}: label={label.Bounds.Width}, needed={natural.DesiredSize.Width}, button={button.Bounds.Width}, reserved={button.MinWidth}, font={label.FontSize}/{button.FontSize}.");
                }
            }
        }
        finally { window.Close(); }
        Console.WriteLine("PASS glyph and label remain visible while busy in eight themes at 100–200% DPI");

        void Flush()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}
