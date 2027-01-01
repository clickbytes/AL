using AL.Desktop;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

/// <summary>What a button says while its action runs, and how it looks in each state.</summary>
internal static class ButtonStateChecks
{
    internal static void Run()
    {
        Labels();
        PendingLabel();
        Sizes();
        Variants();
        Console.WriteLine("PASS button labels while an action runs, sizes and readable states of each variant");
    }

    private static void Labels()
    {
        const string idle = "Reconnect to the session host";
        var button = new Button { Content = "Reconnect" };
        OperationButtonState.SetLabel(button, "Reconnect", "Reconnecting…", idleAutomationName: idle);
        Check(button.Content as string == "Reconnecting…" && Name(button) == "Reconnecting…",
            "A busy button says so.");
        OperationButtonState.SetLabel(button, "Reconnect", null, idleAutomationName: idle);
        Check(button.Content as string == "Reconnect" && Name(button) == idle,
            "An idle button has its own name again.");

        var text = new TextBlock { Text = "Save" };
        button = new Button { Content = text };
        OperationButtonState.SetLabel(button, "Save", "Saving…");
        Check(ReferenceEquals(button.Content, text) && text.Text == "Saving…" && Name(button) == "Saving…",
            "A text block of the content is rewritten, not replaced.");
        var label = new TextBlock();
        OperationButtonState.SetLabel(button, "Save", null, label);
        Check(label.Text == "Save" && text.Text == "Saving…" && Name(button) == "Save", "A given label is written.");
    }

    private static void PendingLabel()
    {
        var text = new TextBlock { Text = "Refresh" };
        var button = new Button { Content = text };
        AutomationProperties.SetName(button, "Refresh hosts");
        using (OperationButtonState.Begin(button, "Refreshing…"))
            Check(text.Text == "Refreshing…" && text.TextTrimming == TextTrimming.CharacterEllipsis &&
                Name(button) == "Refreshing…", "The label says what runs.");
        Check(text.Text == "Refresh" && text.TextTrimming == TextTrimming.None && Name(button) == "Refresh hosts" &&
            ReferenceEquals(button.Content, text) && double.IsNaN(button.Width), "The button is as it was.");

        button = new Button { Content = "Start", Width = 90 };
        using (OperationButtonState.Begin(button, "Starting…"))
            Check(button.Content is TextBlock { Text: "Starting…" }, "A plain caption gives way to the pending one.");
        Check(button.Content as string == "Start" && button.Width == 90, "The caption and the width come back.");
    }

    private static void Sizes()
    {
        var normal = WorkspaceButtonStyle.Create();
        var compact = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        Check(normal.Height == WorkspaceStyle.TitleHeight && compact.Height == WorkspaceStyle.RowHeight &&
            normal.Padding.Left > compact.Padding.Left, "A normal button is larger than a compact one.");
        var action = WorkspaceButtonStyle.CreateAction("Apply", WorkspaceButtonVariant.Primary);
        Check(action.MinWidth == WorkspaceButtonStyle.ActionMinWidth &&
            action.GetValue(WorkspaceButtonStyle.VariantProperty) == WorkspaceButtonVariant.Primary &&
            action.CornerRadius == default, "An action of a dialog has its width, variant and square corners.");
    }

    private static void Variants()
    {
        foreach (var theme in TerminalTheme.All)
            foreach (var variant in Enum.GetValues<WorkspaceButtonVariant>())
                Variant(theme, variant);
    }

    private static void Variant(TerminalTheme theme, WorkspaceButtonVariant variant)
    {
        var context = $"{variant} in {theme.Name}";
        var colors = new ThemeColors(theme);
        var button = WorkspaceButtonStyle.CreateThemed("Act", variant, theme);
        var filled = variant is WorkspaceButtonVariant.Primary or WorkspaceButtonVariant.Danger;
        Check(button.GetValue(WorkspaceButtonStyle.VariantProperty) == variant &&
            button.BorderThickness.Left == (variant == WorkspaceButtonVariant.Ghost ? 0 : 1), "Frame of " + context);
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            var rest = state.Length == 0;
            var background = rest ? Painted(button.Background) : Resource(button, "ButtonBackground" + state);
            var foreground = rest ? Painted(button.Foreground) : Resource(button, "ButtonForeground" + state);
            // A button without a fill is drawn on the surface of its window.
            var behind = background.A == 0 ? colors.Surface : background;
            var ratio = ThemeColors.Contrast(foreground, behind);
            Check(ratio >= 4.5 && (background.A != 0) == (filled || state.Length > 0),
                $"{context} {state}: {foreground} on {background} has contrast {ratio:F2}");
        }
        Check(Resource(button, "ButtonBackgroundDisabled").A == 0 &&
            Resource(button, "ButtonForegroundDisabled") == colors.Secondary, "Disabled " + context);
    }

    private static Color Painted(IBrush? brush) => ((ISolidColorBrush)brush!).Color;

    private static Color Resource(Button button, string key) => Painted((IBrush)button.Resources[key]!);

    private static string? Name(Button button) => AutomationProperties.GetName(button);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
