using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal static class OutputWatchDialog
{
    internal static Task<OutputWatchRequest?> ChooseAsync(TerminalWindow owner, string target, string? watching,
        Action stop)
    {
        var conditions = new (OutputWatchKind Kind, string Title, string Detail)[]
        {
            (OutputWatchKind.Finished, "Command finishes or terminal exits", "Watch for a busy shell returning to its prompt, an exit code or a program status report."),
            (OutputWatchKind.Failed, "Terminal or program fails", "Requires a nonzero terminal exit code or a new failure report."),
            (OutputWatchKind.Waiting, "Program asks for input", "Requires a program that reports waiting for input, permission or sign-in."),
            (OutputWatchKind.Literal, "Text appears", "Match new occurrences in sampled output. Case sensitive, one row at a time."),
            (OutputWatchKind.Quiet, "Output goes quiet", "Seconds without new terminal output, from 1 to 86400.")
        };
        var options = new ComboBox
        {
            Name = "WatchCondition", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = conditions.Select(condition => condition.Title).ToArray(), SelectedIndex = 0
        };
        AutomationProperties.SetName(options, "Notify once when");
        var literal = new TextBox { Name = "WatchText", Watermark = "Exact text", MaxLength = 256 };
        var seconds = new TextBox { Name = "WatchSeconds", Text = "30", MaxLength = 5 };
        AutomationProperties.SetName(literal, "Exact text");
        AutomationProperties.SetName(seconds, "Quiet period in seconds");
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        var start = WorkspaceButtonStyle.CreateAction(watching is null ? "Watch" : "Replace watch", WorkspaceButtonVariant.Primary);
        start.IsDefault = true;
        cancel.IsCancel = true;
        var body = OutputDialog.Body(new TextBlock { Text = $"Notify once for {target}" }, options, hint, literal, seconds);
        var dialog = OutputDialog.Dialog("Watch this terminal", body);
        if (watching is not null)
        {
            var remove = WorkspaceButtonStyle.CreateAction("Stop watch", WorkspaceButtonVariant.Secondary);
            body.Children.Add(new TextBlock { Text = $"This window already watches {watching}.", TextWrapping = TextWrapping.Wrap });
            body.Children.Add(OutputDialog.Actions(remove, cancel, start));
            remove.Click += (_, _) => { owner.CloseAlDialog(dialog); stop(); };
        }
        else body.Children.Add(OutputDialog.Actions(cancel, start));

        OutputWatchRequest? Read()
        {
            if (options.SelectedIndex < 0) return null;
            var (kind, _, detail) = conditions[options.SelectedIndex];
            hint.Text = detail;
            literal.IsVisible = kind == OutputWatchKind.Literal;
            seconds.IsVisible = kind == OutputWatchKind.Quiet;
            if (literal.IsVisible) return string.IsNullOrWhiteSpace(literal.Text) ? null : new(kind, literal.Text);
            if (seconds.IsVisible)
                return int.TryParse(seconds.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
                    value is >= 1 and <= 86400 ? new(kind, Seconds: value) : null;
            return new(kind);
        }
        void Update() => start.IsEnabled = Read() is not null;
        options.SelectionChanged += (_, _) => Update();
        literal.TextChanging += (_, _) => Update();
        seconds.TextChanging += (_, _) => Update();
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        start.Click += (_, _) => { if (Read() is { } request) owner.CloseAlDialog(dialog, request); };
        Update();
        return owner.ShowAlDialogAsync<OutputWatchRequest?>(dialog, () => options.Focus());
    }
}
