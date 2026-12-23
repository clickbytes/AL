using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

/// <summary>Drop-downs, check boxes and numbers look like the text fields beside them, in a window and in a dialog.</summary>
internal static class FieldStyleChecks
{
    internal static void Run(Action<Window, double> setScaling)
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            foreach (var theme in TerminalTheme.All)
            {
                VisualConsistencyChecks.SetTheme(window, theme);
                var host = AlDialogHost.For(window);
                var fields = new Fields();
                var dialog = new Window { Title = "Fields", Width = 420, Content = fields.Panel };
                _ = host.ShowAsync<bool>(dialog, theme);
                VisualConsistencyChecks.Flush(window);
                Check(window, fields, theme, "dialog");
                foreach (var scale in new[] { 1.0, 1.5 })
                {
                    setScaling(window, scale);
                    fields.Choice.Focus(NavigationMethod.Tab);
                    VisualConsistencyChecks.Flush(window);
                    VisualConsistencyChecks.Capture(window, theme, scale, "fields");
                }
                setScaling(window, 1.0);
                host.Cancel();
                VisualConsistencyChecks.Flush(window);
            }
            foreach (var theme in TerminalTheme.All)
            {
                VisualConsistencyChecks.SetTheme(window, theme);
                var fields = new Fields();
                var overlay = window.GetVisualDescendants().OfType<Panel>().First();
                overlay.Children.Add(fields.Panel);
                VisualConsistencyChecks.Flush(window);
                Check(window, fields, theme, "window");
                overlay.Children.Remove(fields.Panel);
            }
        }
        finally { window.Close(); }
        Console.WriteLine("PASS drop-downs, check boxes and numbers match text fields in every theme");
    }

    private static void Check(Window window, Fields fields, TerminalTheme theme, string place)
    {
        var colors = new ThemeColors(theme);
        var context = $"{theme.Name} {place}";
        // A dialog focuses its first field; compare the fields at rest.
        fields.Unchecked.Focus();
        VisualConsistencyChecks.Flush(window);
        var text = Part<Border>(fields.Text, "PART_BorderElement");
        var choice = Part<Border>(fields.Choice, "Background");
        Expect(choice.Background, colors.Field, context + " drop-down background");
        Same(choice.Background, text.Background, context + " drop-down and text background");
        Same(choice.BorderBrush, text.BorderBrush, context + " drop-down and text border");
        Same(fields.Choice.Foreground, fields.Text.Foreground, context + " drop-down and text color");
        // The same size in both places keeps a dialog field equal to a field on a page.
        VisualConsistencyChecks.ExpectFieldSizes(fields.Panel, context);
        foreach (var box in new[] { fields.Checked, fields.Unchecked })
            if (box.Bounds.Height != WorkspaceStyle.FieldHeight || box.FontSize != WorkspaceStyle.FontSize ||
                Part<Border>(box, "NormalRectangle").Bounds.Size != new Size(16, 16))
                throw new InvalidOperationException($"{context}: check box {box.Bounds.Size} with text size {box.FontSize}.");
        Same(Part<Border>(fields.Off, "Background").Background, Part<Border>(fields.TextOff, "PART_BorderElement").Background,
            context + " disabled background");
        Expect(Part<Border>(fields.Checked, "NormalRectangle").Background, colors.Focus, context + " checked box");
        Expect(Part<Border>(fields.Unchecked, "NormalRectangle").Background, colors.Field, context + " empty box");

        fields.Choice.IsDropDownOpen = true;
        VisualConsistencyChecks.Flush(window);
        var popup = fields.Choice.GetVisualDescendants().OfType<Popup>().Single();
        var list = (Border)popup.Child!;
        Expect(list.Background, Color.Parse(theme.Roles.OverlayBackground), context + " list background");
        Expect(list.BorderBrush, Color.Parse(theme.Roles.OverlayBorder), context + " list border");
        var item = list.GetVisualDescendants().OfType<ComboBoxItem>().Single(candidate => candidate.IsSelected);
        var row = item.GetVisualDescendants().OfType<ContentPresenter>().First();
        Expect(row.Background, colors.Selected, context + " selected row");
        if (ThemeColors.Contrast(((ISolidColorBrush)row.Foreground!).Color, colors.Selected) < 4.5)
            throw new InvalidOperationException(context + ": the selected row is hard to read.");
        if (TopLevel.GetTopLevel(list) is Window open && !ReferenceEquals(open, window))
            VisualConsistencyChecks.Capture(open, theme, 1, "fields-list-" + place);
        else VisualConsistencyChecks.Capture(window, theme, 1, "fields-list-" + place);
        fields.Choice.IsDropDownOpen = false;
        VisualConsistencyChecks.Flush(window);
    }

    private static T Part<T>(Control control, string name) where T : Control =>
        control.GetVisualDescendants().OfType<T>().First(part => part.Name == name);

    private static void Same(IBrush? actual, IBrush? expected, string context) =>
        Expect(actual, ((ISolidColorBrush)expected!).Color, context);

    private static void Expect(IBrush? actual, Color expected, string context)
    {
        if ((actual as ISolidColorBrush)?.Color != expected)
            throw new InvalidOperationException($"{context}: {(actual as ISolidColorBrush)?.Color} instead of {expected}.");
    }

    private sealed class Fields
    {
        private static readonly string[] Items = ["Claude Code", "Codex", "Another agent"];
        internal TextBox Text { get; } = new() { Text = "Personal" };
        internal TextBox TextOff { get; } = new() { Text = "Disabled text", IsEnabled = false };
        internal ComboBox Choice { get; } = new() { ItemsSource = Items, SelectedIndex = 0, MinWidth = 210 };
        internal ComboBox Off { get; } = new() { ItemsSource = Items, SelectedIndex = 1, MinWidth = 210, IsEnabled = false };
        internal CheckBox Checked { get; } = new() { Content = "Checked", IsChecked = true };
        internal CheckBox Unchecked { get; } = new() { Content = "Unchecked" };
        internal StackPanel Panel { get; }

        internal Fields() => Panel = new StackPanel
        {
            Spacing = 6, Margin = new Thickness(16),
            Children = { Text, Choice, new ComboBox { ItemsSource = Items, SelectedIndex = 1, MinWidth = 210 }, TextOff, Off, Checked,
                Unchecked, new CheckBox { Content = "Disabled", IsChecked = true, IsEnabled = false },
                new NumericUpDown { Value = 40, Width = 130, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left } }
        };
    }
}
