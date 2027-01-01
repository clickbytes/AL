using AL.Commands;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using static AL.Commands.CapabilityRegistry;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private static readonly CapabilityRegistry capabilities = ForDesktop(TerminalTheme.All.Select(t => t.Name).ToArray());
    private readonly AlcHistory alcHistory = new(capabilities);
    private readonly CommandsPanel alcPanel = new();
    private readonly TerminalView previewTerminal = new() { Focusable = false, IsHitTestVisible = false };
    private readonly Grid terminalArea = new();
    private Border? previewPane;
    private readonly HashSet<Guid> splitViews = [];
    private AlcTarget? alcTarget;
    private bool alcInvalidationShown;
    private IInputElement? alcReturnFocus;
    private Guid? ActiveViewId => ActiveLayout?.ActivePaneId ?? tabs.FindSession(controller.Current?.Id)?.ViewId;

    private void ApplyTextSizeAction(TerminalTextSizeAction action)
    {
        if (ActivePane is { } pane)
        {
            ApplyPaneTextSizeAction(pane.PaneId, action);
            return;
        }
        ApplyPrimaryTextSize(action);
    }

    private void ApplyPrimaryTextSize(TerminalTextSizeAction action)
    {
        if (tabs.FindSession(controller.Current?.Id) is not { } primary) return;
        var size = TerminalTextSize.OverrideAfter(action, terminal.TerminalFontSize);
        if (size is int value) fontSizes[primary.ViewId] = value;
        else fontSizes.Remove(primary.ViewId);
        RefreshTerminalStyle(controller.Current?.Id);
        terminal.Feedback.TextSizeChanged(terminal.TerminalFontSize, size is null);
        MarkMainSnapshotDirty();
    }

    internal void ApplyPaneTextSizeAction(Guid paneId, TerminalTextSizeAction action)
    {
        if (panes.GetValueOrDefault(paneId) is not { } pane) return;
        pane.ApplyTextSizeAction(action, settings.TerminalFontSize);
        MarkMainSnapshotDirty();
    }
    private static bool HasThemeCapability => capabilities.Find(CapabilityRegistry.Theme)?.WritePermission == StyleWrite;

    private Grid BuildTerminalArea()
    {
        terminal.TextSizeActionRequested += action =>
        {
            if (!BlocksTerminalInput) ApplyPrimaryTextSize(action);
        };
        terminal.SetInputPreferences(TerminalInputOptions.From(bindings, settings.Current));
        var label = Label("Read-only preview", 12, Muted);
        label.Margin = new Thickness(12, 4);
        DockPanel.SetDock(label, Dock.Top);
        previewPane = new Border
        {
            IsVisible = false, BorderBrush = ThemeBorder, BorderThickness = new Thickness(1, 0, 0, 0),
            Child = new DockPanel { Children = { label, previewTerminal } }
        };
        Grid.SetColumn(previewPane, 1);
        terminalArea.ColumnDefinitions = new ColumnDefinitions("*,0");
        terminalArea.Children.Add(terminal);
        terminalArea.Children.Add(previewPane);
        return terminalArea;
    }

    private TerminalFrame? previewFrame;

    private void RefreshAlcScope()
    {
        if (alcPanel.IsVisible && !alcInvalidationShown && alcTarget?.TargetBlocker is { } blocker)
        {
            alcInvalidationShown = true;
            alcPanel.RefreshScope(blocker);
        }
    }

    private void RefreshTerminalStyle(Guid? sessionId)
    {
        RefreshAlcScope();
        var view = tabs.FindSession(sessionId);
        var size = view is not null && fontSizes.TryGetValue(view.ViewId, out var saved) ? saved : settings.TerminalFontSize;
        if (terminal.TerminalFontSize != size)
        {
            terminal.TerminalFontSize = previewTerminal.TerminalFontSize = size;
            QueueResize();
        }
        var visible = view is not null && splitViews.Contains(view.ViewId);
        if (previewPane!.IsVisible != visible)
        {
            previewPane.IsVisible = visible;
            terminalArea.ColumnDefinitions[1].Width = visible ? GridLength.Star : new GridLength(0);
        }
        var frame = visible ? controller.Frame : null;
        if (!ReferenceEquals(previewFrame, frame))
        {
            previewFrame = frame;
            previewTerminal.Show(frame);
        }
    }

    private void OpenAlc()
    {
        if (closing || !alcPanel.CanOpen) return;
        search.Dismiss(false);
        if (palette.IsVisible) palette.Dismiss();
        alcReturnFocus = FocusManager?.GetFocusedElement();
        var capturedView = ActiveViewId;
        var target = new AlcTarget(this, CaptureCommandTarget(capturedView));
        alcTarget = target;
        alcInvalidationShown = false;
        var scope = capturedView is null ? "Window" : $"Window and active pane · {heading.Text}";
        var prompt = new AlcPrompt(commandCatalog, alcHistory,
            new ContributedAlcTarget(target, Contributed, capturedView, () => target.TargetBlocker,
                id => RunWorkspaceActionAsync(id, capturedView)),
            capturedView, () => target.TargetBlocker is null);
        alcPanel.Open(scope, prompt.Suggest, prompt.History, () => alcHistory.Entries.Count > 0, alcHistory.Clear,
            prompt.Preview, prompt.ExecuteAsync);
    }

    private void RestoreAlcFocus()
    {
        var previous = alcReturnFocus;
        alcReturnFocus = null;
        if (alcInvalidationShown || previous is TerminalView || previous?.Focus() != true)
            RestoreWorkspaceFocus();
        alcTarget = null;
    }

    private sealed class AlcTarget(TerminalWindow window, CommandTarget target) : IAlcTarget
    {
        private Guid? view => target.View;
        private SessionTarget? writer => target.Writer;
        public string? TargetBlocker => window.CommandBlocker(target);

        public void Validate(Capability capability, AlcIntent intent)
        {
            if (TargetBlocker is { } stale)
                throw new InvalidOperationException(stale);
            if (capability.Scope == CapabilityScope.View && view is null)
                throw new InvalidOperationException("The selected screen changed. Reopen the AL command console to select the current target.");
            var allowed = intent switch
            {
                AlcIntent.Read => capability.ReadPermission is StyleRead or ResourceRead,
                AlcIntent.Write => capability.WritePermission is StyleWrite or ResourceWrite,
                AlcIntent.Invoke => AllowsAction(capability.Id),
                _ => false
            };
            if (!allowed) throw new InvalidOperationException("Operation is unavailable here.");
            if (intent == AlcIntent.Invoke && (window.ListedRefusal(capability.Id) ??
                window.ActionBlocker(capability.Id, view)) is { } blocker)
                throw new InvalidOperationException(blocker);
            if (intent == AlcIntent.Write && capability.Id == CpuLimit)
            {
                var owner = window.ActiveController;
                var lease = SessionCpuLimit.RequireWriter(writer, owner.ActiveWriter);
                if (!SessionCpuLimit.CanApply(owner.Current, lease)) throw Unsupported(capability.Id);
            }
            if (intent == AlcIntent.Write && capability.Id == CapabilityRegistry.Theme && window.themeSelection.Previewing)
                throw new InvalidOperationException("Close the theme preview first.");
        }

        public int ReadInteger(string id) => id == CapabilityRegistry.FontSize
            ? window.ActiveTerminal.TerminalFontSize : throw Unsupported(id);
        public string ReadChoice(string id) => id == CapabilityRegistry.Theme
            ? window.committedTheme.Name : throw Unsupported(id);

        public void WriteInteger(string id, int value)
        {
            if (id != CapabilityRegistry.FontSize || view is not Guid selectedView) throw Unsupported(id);
            window.SetAlcFontSize(selectedView, value);
        }

        public async ValueTask<int> ApplyIntegerAsync(string id, int? value, CancellationToken cancellation)
        {
            if (id != CpuLimit)
            {
                cancellation.ThrowIfCancellationRequested();
                if (value is int number) WriteInteger(id, number);
                return ReadInteger(id);
            }
            var owner = window.ActiveController;
            if (TargetBlocker is { } stale) throw new InvalidOperationException(stale);
            if (owner.Current is not { Exited: false } selected) throw Unsupported(id);
            try
            {
                if (value is int requested)
                {
                    // The budget of the terminal that the write changes. The inspector can show another one.
                    var lease = SessionCpuLimit.RequireWriter(writer, owner.ActiveWriter);
                    await window.RequireLiveCpuWithinBudgetAsync(new(owner.Generation, lease.Id), Cap(requested),
                        () => window.ActiveController == owner && owner.ActiveWriter == lease);
                    if (TargetBlocker is { } changedTarget) throw new InvalidOperationException(changedTarget);
                }
                var resources = await SessionCpuLimit.ExplainAsync(value is int limit
                    ? SessionCpuLimit.ApplyAsync(owner, writer, Cap(limit), cancellation)
                    : owner.ReadResourcesAsync(selected.Id, null, null, cancellation));
                if (TargetBlocker is { } changed) throw new InvalidOperationException(changed);
                return SessionCpuLimit.Confirmed(resources) ?? 0;
            }
            finally
            {
                if (value is not null && TargetBlocker is null) window.ReloadResources();
            }
        }

        // 0 is how the console writes and reads "no limit".
        private static int? Cap(int basisPoints) => basisPoints == 0 ? null : basisPoints;

        public void WriteChoice(string id, string value)
        {
            if (id != CapabilityRegistry.Theme) throw Unsupported(id);
            window.CommitTheme(TerminalTheme.All.Single(t => t.Name == value));
        }

        public Task<string> InvokeAsync(string id, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return MessageAsync();

            async Task<string> MessageAsync() => (await window.RunWorkspaceActionAsync(id, view)).Message;
        }

        private static InvalidOperationException Unsupported(string id) => new($"No handler for {id}.");
    }

    private void SetAlcFontSize(Guid view, int size)
    {
        if (view != ActiveViewId ||
            capabilities.Find(CapabilityRegistry.FontSize) is not { WritePermission: StyleWrite } font ||
            size < font.Minimum || size > font.Maximum)
            throw new InvalidOperationException("Font size or selected terminal is unavailable.");

        if (ActivePane is { } pane)
        {
            pane.SetFontSize(size, isOverride: true);
            return;
        }
        fontSizes[view] = size;
        RefreshTerminalStyle(controller.Current?.Id);
    }

    private static bool AllowsAction(string id) =>
        capabilities.Find(id) is { Kind: CapabilityKind.Action } entry && entry.ExecutePermission == id;

    private string? ActionBlocker(string id, Guid? view)
    {
        if (!AllowsAction(id) || closing) return "Operation unavailable.";
        if (id == CapabilityRegistry.SplitView)
            return view is not null && view == ActiveViewId ? null : "Select a terminal first.";
        if (!controller.Connected || controller.Busy) return "Session host is unavailable or busy.";
        if (id == NewSession)
        {
            var shell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
            return shell is not null && ShellSelection.CanStart(shell, controller.Shells) ? null
                : "Choose an available default shell.";
        }
        if (view == ActiveViewId && ActivePane is not null)
        {
            if (id == EndSession && ActiveController.ActiveWriter is null) return "Take control before ending the terminal.";
            return null;
        }
        if (tabs.FindView(view) is not { } tab) return "The selected screen is unavailable.";
        if (id == EndSession && controller.ActiveWriter?.Id != tab.SessionId)
            return "Take control of the selected terminal before ending it.";
        return null;
    }

    private async Task<CommandOutcome> RunWorkspaceActionAsync(string id, Guid? view)
    {
        if (ActionBlocker(id, view) is { } blocker) return CommandOutcome.Refused(blocker);
        CommandOutcome? outcome = null;
        var said = await Notices.PostedByAsync(async () => outcome = await ActAsync());
        // What the action already said is its result, and is not posted a second time.
        return said is not null ? CommandOutcome.From(said) : outcome!;

        async Task<CommandOutcome> ActAsync()
        {
            switch (id)
            {
                case InspectResources: return new(await ShowResourcesAsync(view!.Value));
                case NewSession:
                    return await NewTabAsync()
                        ? new("New screen opened.") : new("No screen was opened.", NoticeSeverity.Information);
                case CapabilityRegistry.DetachSession:
                    return await MoveActivePaneToBackgroundAsync()
                        ? new("Moved to background. The terminal keeps running.")
                        : new("Nothing was closed.", NoticeSeverity.Information);
                case EndSession:
                    // A declined question ends nothing, and is not a success.
                    return await EndActiveTerminalAsync()
                        ? new("Terminal ended.") : new("Terminal was not ended.", NoticeSeverity.Information);
                case CapabilityRegistry.SplitView:
                    if (view != ActiveViewId) return CommandOutcome.Refused("The selected screen changed.");
                    var opened = splitViews.Add(view!.Value);
                    if (!opened) splitViews.Remove(view.Value);
                    RefreshTerminalStyle(controller.Current?.Id);
                    return new(opened ? "Read-only split opened." : "Read-only split closed.");
                default: return CommandOutcome.Refused("Operation unavailable.");
            }
        }
    }
}
