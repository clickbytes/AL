using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using static AgentAccountsPageDriver;

/// <summary>The accounts page keeps its controls in view at each width, scale and theme.</summary>
internal static class AgentAccountsLayoutChecks
{
    internal static void CheckLayout(Window window, AgentAccountsView page, Action<Window, double> setScaling)
    {
        var longRow = Rows(page)[0];
        var missing = Rows(page)[1];
        if (!Texts(missing).Any(text => text.Contains("Folder missing", StringComparison.Ordinal)))
            throw new InvalidOperationException("The missing folder is not stated.");
        foreach (var scale in new[] { 1.0, 1.5, 2.0 })
        {
            setScaling(window, scale);
            foreach (var width in new[] { 1100, 740 })
            {
                window.Width = width;
                Flush(window);
                ExpectInBounds(window, page, scale);
                Click(window, Find<Button>(page, "AgentNew"));
                Find<TextBox>(page, "AgentFormName").Text = "Long " + new string('n', 50);
                Find<TextBox>(page, "AgentFormFolder").Text = longRow.Row.Folder;
                Flush(window);
                if (!Find<TextBlock>(page, "AgentFormPreview").Text!.EndsWith(
                    Path.Combine(longRow.Row.Folder, "Long " + new string('n', 50)), StringComparison.Ordinal))
                    throw new InvalidOperationException("The full folder path is not previewed.");
                ExpectInBounds(window, page, scale);
                Click(window, Find<Button>(page, "AgentFormCancel"));
                Choose(window, longRow, "AgentMenuRename");
                ExpectInBounds(window, page, scale);
                Press(window, Key.Escape, PhysicalKey.Escape);
                if (longRow.IsRenaming || !page.IsEffectivelyVisible)
                    throw new InvalidOperationException("Escape must close the name editor and stay on the page.");
            }
        }
        setScaling(window, 1.0);
        window.Width = 900;
        Flush(window);
    }

    // Images are written only when AL_PALETTE_EVIDENCE names a folder.
    internal static void Capture(TerminalWindow window, AgentAccountsView page, Action<Window, double> setScaling)
    {
        foreach (var theme in new[] { TerminalTheme.Carbon, TerminalTheme.All.Single(item => item.Name == "Paper") })
        {
            VisualConsistencyChecks.SetTheme(window, theme);
            Flush(window);
            var warning = Rows(page)[0].GetVisualDescendants().OfType<TextBlock>()
                .Single(block => block.Name?.StartsWith("AgentSignInWarning_") == true);
            if (((Avalonia.Media.ISolidColorBrush)warning.Foreground!).Color != new ThemeColors(theme).Warning)
                throw new InvalidOperationException("The warning does not follow the theme: " + theme.Name);
            foreach (var (width, height, scale) in new[] { (1000, 640, 1.0), (740, 640, 1.5) })
            {
                setScaling(window, scale);
                window.Width = width;
                window.Height = height;
                Flush(window);
                VisualConsistencyChecks.Capture(window, theme, scale, $"agents-{width}");
                Click(window, Find<Button>(page, "AgentNew"));
                Find<TextBox>(page, "AgentFormName").Text = "Personal";
                Find<TextBox>(page, "AgentFormFolder").Text = @"D:\Accounts";
                Flush(window);
                Find<Control>(page, "AgentAccountForm").BringIntoView();
                Flush(window);
                VisualConsistencyChecks.Capture(window, theme, scale, $"agents-form-{width}");
                Find<Control>(page, "AgentFoundAccounts").BringIntoView();
                Flush(window);
                VisualConsistencyChecks.Capture(window, theme, scale, $"agents-found-{width}");
                Click(window, Find<Button>(page, "AgentFormCancel"));
            }
            Choose(window, Rows(page)[0], "AgentMenuRemove");
            Wait(window, () => AlDialogHost.For(window).IsOpen, "Removing did not ask.");
            VisualConsistencyChecks.Capture(window, theme, window.RenderScaling, "agents-remove");
            AlDialogHost.For(window).Cancel();
            Flush(window);
        }
        setScaling(window, 1.0);
    }
}
