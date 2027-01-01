using AL.Workspaces;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum RecoveryExtra { Settings, SavedTool, KeepText, ViewText, DeleteText }

internal sealed record SessionRecoveryActions(
    Func<WorkspacePaneSnapshot, StartBlocker> Blocker,
    Func<Guid, Task<string>> Start,
    Func<Guid, RecoveryExtra, Task<string>> Run);

/// <summary>What a person does to get the terminals of a session back.</summary>
internal sealed class SessionRecoverySection : StackPanel, ISessionSection
{
    private readonly SessionRecoveryActions actions;
    private readonly AgentPaneTitle titles;
    private readonly TextBlock state;
    private readonly Button start;
    private readonly TextBlock explanation;
    private readonly StackPanel skipped = new() { Spacing = 2 };
    private readonly TextBlock status;
    private readonly TextBlock closedReason;
    private readonly WrapPanel extras = new() { ItemSpacing = 8, LineSpacing = 6 };
    private readonly IBrush muted;
    private SessionDetail? session;
    private Guid? requested;
    private bool working;

    internal SessionRecoverySection(SessionRecoveryActions actions, AgentPaneTitle titles, IBrush text, IBrush muted,
        IBrush accent, IBrush border)
    {
        this.actions = actions;
        this.titles = titles;
        this.muted = muted;
        Spacing = 8;
        state = Line("", text);
        state.Name = "RecoveryStateText";
        start = WorkspaceButtonStyle.CreateOutline("Start the ended terminals again", accent, accent, "StartEndedTerminals");
        start.HorizontalAlignment = HorizontalAlignment.Left;
        start.Click += async (_, _) => await RunAsync(actions.Start, start, "Preparing terminals…");
        explanation = Line("Each starts in its saved folder with its saved profile. Earlier commands are not run again.", muted);
        status = Line("", muted);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        closedReason = Line("Open this session to use these.", muted);
        Extra("Folder and tool to use after a restart…", RecoveryExtra.Settings, "RecoverySettings", text, border);
        Extra("Continue the saved conversation or connection…", RecoveryExtra.SavedTool, "RecoverySavedTool", text, border);
        Extra("Keep the text of the current terminal…", RecoveryExtra.KeepText, "KeepTerminalText", text, border);
        Extra("View the kept text", RecoveryExtra.ViewText, "ViewKeptText", text, border);
        Extra("Delete the kept text…", RecoveryExtra.DeleteText, "DeleteKeptText", text, border);
        Children.Add(WorkspaceStyle.SectionHeading("After a restart", accent));
        Children.Add(state);
        Children.Add(start);
        Children.Add(explanation);
        Children.Add(skipped);
        Children.Add(status);
        Children.Add(WorkspaceStyle.Section("More",
            new StackPanel { Spacing = 6, Children = { closedReason, extras } }, text, "RecoveryMore"));
    }

    public Control View => this;

    /// <summary>Shows the section for this session, also while all its terminals run.</summary>
    internal void Request(Guid id) => requested = id;

    public void Show(SessionDetail? detail)
    {
        if (detail?.Summary.Id != session?.Summary.Id) status.Text = "";
        session = detail;
        skipped.Children.Clear();
        if (detail is null)
        {
            IsVisible = false;
            return;
        }
        var panes = detail.Screens.SelectMany(screen => screen.Panes).ToArray();
        var names = detail.Screens.SelectMany(s => titles.Saved(s.Panes.Select(p => p.Saved)))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        var recovery = RecoveryState.Of(panes);
        IsVisible = recovery.NeedsAttention || detail.Summary.Id == requested;
        state.Text = recovery.Sentence;
        var ended = panes.Where(pane => pane.State == SessionPaneState.Ended).ToArray();
        foreach (var pane in ended)
            if (Reason(actions.Blocker(pane.Saved)) is { } reason)
                skipped.Children.Add(Line($"{names[pane.Id]} · {reason}", muted));
        if (!working) UpdateStartLabel(detail);
        start.IsVisible = explanation.IsVisible =
            ended.Any(pane => actions.Blocker(pane.Saved) == StartBlocker.None);
        closedReason.IsVisible = !detail.HasWindow;
        status.IsVisible = !string.IsNullOrEmpty(status.Text);
        EnableActions();
    }

    private void Extra(string label, RecoveryExtra extra, string name, IBrush text, IBrush border)
    {
        var button = WorkspaceButtonStyle.CreateOutline(label, text, border, name);
        var pending = extra switch
        {
            RecoveryExtra.Settings => "Reading settings…",
            RecoveryExtra.SavedTool => "Reading saved tool…",
            RecoveryExtra.KeepText => "Keeping text…",
            RecoveryExtra.ViewText => "Reading text…",
            RecoveryExtra.DeleteText => "Deleting text…",
            _ => throw new ArgumentOutOfRangeException(nameof(extra))
        };
        button.Click += async (_, _) => await RunAsync(id => actions.Run(id, extra), button, pending);
        extras.Children.Add(button);
    }

    private async Task RunAsync(Func<Guid, Task<string>> action, Button button, string pending)
    {
        if (working || session is not { Summary.Id: var id }) return;
        working = true;
        EnableActions();
        try
        {
            string result;
            using (OperationButtonState.Begin(button, pending)) result = await action(id);
            if (session?.Summary.Id != id) return;
            status.Text = result;
            status.IsVisible = !string.IsNullOrEmpty(result);
        }
        finally
        {
            working = false;
            if (session is not null) UpdateStartLabel(session);
            EnableActions();
        }
    }

    private void UpdateStartLabel(SessionDetail detail) =>
        start.Content = detail.HasScreens ? "Start the ended terminals again" : "Open and start the ended terminals";

    private void EnableActions()
    {
        start.IsEnabled = !working;
        extras.IsEnabled = !working && session is { HasWindow: true };
    }

    private static string? Reason(StartBlocker blocker) => blocker switch
    {
        StartBlocker.Agent => "Agent terminals are started one at a time from the pane menu.",
        StartBlocker.Ssh => "SSH terminals are reconnected from the pane menu.",
        StartBlocker.Unavailable => "The saved profile is not available.",
        _ => null
    };

    private static TextBlock Line(string value, IBrush color)
    {
        var line = WorkspaceStyle.Label(value, color);
        line.TextWrapping = TextWrapping.Wrap;
        return line;
    }
}
