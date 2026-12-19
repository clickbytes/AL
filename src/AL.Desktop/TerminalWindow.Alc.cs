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
    private readonly Dictionary<Guid, int> fontSizes = new();
    private readonly TerminalView previewTerminal = new() { Focusable = false, IsHitTestVisible = false };
    private readonly Grid terminalArea = new();
    private Border? previewPane;
    private TerminalTheme committedTheme = TerminalTheme.Carbon;
    private bool themePreviewActive;
    private readonly HashSet<Guid> splitViews = [];
    private long activeViewRevision;
    private AlcTarget? alcTarget;
    private bool alcInvalidationShown;
    private IInputElement? alcReturnFocus;
    private Guid? ActiveViewId => ActiveLayout?.ActivePaneId ?? tabs.FindSession(controller.Current?.Id)?.ViewId;
    private static bool HasThemeCapability => capabilities.Find(CapabilityRegistry.Theme)?.WritePermission == StyleWrite;

    private Grid BuildTerminalArea()
    {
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
        var size = view is not null && fontSizes.TryGetValue(view.ViewId, out var saved) ? saved : DefaultFontSize;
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
        var revision = activeViewRevision;
        var target = new AlcTarget(this, capturedView, revision, ActiveController.ActiveWriter);
        alcTarget = target;
        alcInvalidationShown = false;
        var scope = capturedView is null ? "Window" : $"Window and active pane · {heading.Text}";
        bool ViewAvailable() => capturedView is not null && target.TargetBlocker is null;
        string[] History()
        {
            var currentView = ViewAvailable() ? capturedView : null;
            return alcHistory.Entries.Where(entry => entry.ViewId is null || entry.ViewId == currentView)
                .Select(entry => entry.Command).Distinct(StringComparer.Ordinal).ToArray();
        }
        alcPanel.Open(scope, text => target.TargetBlocker is not null ? [] :
            History().Where(command => command.StartsWith(text.TrimStart(),
                StringComparison.OrdinalIgnoreCase)).Take(8).Concat(SuggestAlc(text, ViewAvailable()))
                .Distinct(StringComparer.Ordinal).ToArray(),
            History, () => alcHistory.Entries.Count > 0, alcHistory.Clear, text =>
        {
            var plan = AlcParser.Parse(text, capabilities);
            target.Validate(plan.Capability, plan.Intent);
            return plan.Intent switch
            {
                AlcIntent.Write => $"Set {plan.Capability.Id} to {plan.Value}",
                AlcIntent.Invoke => $"Run {plan.Capability.Id}",
                _ => $"Read {plan.Capability.Id}"
            };
        }, async text =>
        {
            var plan = AlcParser.Parse(text, capabilities);
            var result = await AlcDispatcher.ExecuteAsync(plan, target);
            if (plan.Intent is AlcIntent.Read or AlcIntent.Write)
                alcHistory.RecordSuccess(plan, capturedView);
            return result;
        });
        RefreshInputTarget();
    }

    private void RestoreAlcFocus()
    {
        var previous = alcReturnFocus;
        alcReturnFocus = null;
        if (alcInvalidationShown || previous is TerminalView || previous?.Focus() != true)
            RestoreWorkspaceFocus();
        alcTarget = null;
    }

    private static IReadOnlyList<string> SuggestAlc(string command, bool viewAvailable)
    {
        var prefix = command.TrimStart();
        var equal = prefix.IndexOf('=');
        if (equal >= 0)
        {
            var capability = capabilities.Find(prefix[..equal].TrimEnd());
            if (capability?.Choices is not { } choices || !viewAvailable && capability.Scope == CapabilityScope.View)
                return [];
            var valuePrefix = prefix[(equal + 1)..].Trim().TrimStart('"');
            return choices.Where(c => c.StartsWith(valuePrefix, StringComparison.OrdinalIgnoreCase))
                .Select(c => $"{capability.Id} = \"{c}\"").ToArray();
        }
        return capabilities.Entries.Where(c => viewAvailable || c.Scope == CapabilityScope.Window).Select(c => c.Id)
            .Where(id => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private sealed class AlcTarget(TerminalWindow window, Guid? view, long revision, SessionTarget? writer) : IAlcTarget
    {
        private string? invalidation;
        public string? TargetBlocker => invalidation ??= FindBlocker();

        private string? FindBlocker()
        {
            if (window.closing || view != window.ActiveViewId || revision != window.activeViewRevision)
                return "The selected tab changed. Reopen Commands to select the current target.";
            if (writer != window.ActiveController.ActiveWriter)
                return "Session control changed. Reopen Commands to select the current target.";
            return null;
        }

        public void Validate(Capability capability, AlcIntent intent)
        {
            if (TargetBlocker is { } stale)
                throw new InvalidOperationException(stale);
            if (capability.Scope == CapabilityScope.View && view is null)
                throw new InvalidOperationException("The selected tab changed. Reopen Commands to select the current target.");
            var allowed = intent switch
            {
                AlcIntent.Read => capability.ReadPermission is StyleRead or ResourceRead,
                AlcIntent.Write => capability.WritePermission is StyleWrite or ResourceWrite,
                AlcIntent.Invoke => AllowsAction(capability.Id),
                _ => false
            };
            if (!allowed) throw new InvalidOperationException("Operation is unavailable here.");
            if (intent == AlcIntent.Invoke && window.ActionBlocker(capability.Id, view) is { } blocker)
                throw new InvalidOperationException(blocker);
            if (intent == AlcIntent.Write && capability.Id == CpuLimit)
                SessionCpuLimit.RequireWriter(writer, window.ActiveController.ActiveWriter);
            if (intent == AlcIntent.Write && capability.Id == CapabilityRegistry.Theme && window.themePreviewActive)
                throw new InvalidOperationException("Close the theme preview first.");
        }

        public int ReadInteger(string id) => id == CapabilityRegistry.FontSize
            ? window.ActiveTerminal.TerminalFontSize : throw Unsupported(id);
        public string ReadChoice(string id) => id == CapabilityRegistry.Theme
            ? window.committedTheme.Name : throw Unsupported(id);

        public void WriteInteger(string id, int value)
        {
            if (id != CapabilityRegistry.FontSize || view is null) throw Unsupported(id);
            window.SetAlcFontSize(view.Value, value);
        }

        public async ValueTask<int> ApplyIntegerAsync(string id, int? value, CancellationToken cancellation)
        {
            if (id != CpuLimit)
            {
                cancellation.ThrowIfCancellationRequested();
                if (value is int number) WriteInteger(id, number);
                return ReadInteger(id);
            }
            if (window.ActiveController.Current is not { } selected) throw Unsupported(id);
            var resources = value is int limit
                ? await SessionCpuLimit.ApplyAsync(window.ActiveController, writer, limit, cancellation)
                : await window.ActiveController.ReadResourcesAsync(selected.Id, null, null, cancellation);
            if (value is not null && TargetBlocker is null) window.ReloadResources();
            return resources.LocalCpuBasisPoints is { State: ResourceReadingState.Known, Value: int measured }
                ? measured : throw new InvalidOperationException($"Local CPU cap is {resources.LocalCpuBasisPoints.State}.");
        }

        public void WriteChoice(string id, string value)
        {
            if (id != CapabilityRegistry.Theme) throw Unsupported(id);
            window.CommitTheme(TerminalTheme.All.Single(t => t.Name == value));
        }

        public Task<string> InvokeAsync(string id, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return window.RunWorkspaceActionAsync(id, view);
        }

        private static InvalidOperationException Unsupported(string id) => new($"No handler for {id}.");
    }

    private void SetAlcFontSize(Guid view, int size)
    {
        if (view != ActiveViewId ||
            capabilities.Find(CapabilityRegistry.FontSize) is not { WritePermission: StyleWrite } font ||
            size < font.Minimum || size > font.Maximum)
            throw new InvalidOperationException("Font size or selected tab is unavailable.");

        if (ActivePane is not null)
        {
            ActiveTerminal.TerminalFontSize = size;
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
            return view is not null && view == ActiveViewId ? null : "Select a terminal tab first.";
        if (!controller.Connected || controller.Busy) return "Session host is unavailable or busy.";
        if (id == NewSession)
        {
            var shell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
            return shell is not null && controller.Shells.Contains(shell) ? null : "Choose an available default shell.";
        }
        if (view == ActiveViewId && ActivePane is not null)
        {
            if (id == EndSession && ActiveController.ActiveWriter is null) return "Take control before ending the session.";
            return null;
        }
        if (tabs.FindView(view) is not { } tab) return "The selected tab is unavailable.";
        if (id == EndSession && controller.ActiveWriter?.Id != tab.SessionId)
            return "Take control of the selected session before ending it.";
        return null;
    }

    private async Task<string> RunWorkspaceActionAsync(string id, Guid? view)
    {
        if (ActionBlocker(id, view) is { } blocker) return blocker;
        switch (id)
        {
            case InspectResources: return await ShowResourcesAsync(view!.Value);
            case NewSession: await NewTabAsync(); break;
            case DetachSession: await CloseTabAsync(false); break;
            case EndSession:
                var owner = ActiveController;
                var session = owner.Current?.Id;
                await CloseTabAsync(true);
                return owner.Current?.Id != session || owner.Current is { Exited: true }
                    ? "Session ended." : "Session was not ended.";
            case CapabilityRegistry.SplitView:
                if (view != ActiveViewId) return "The selected tab changed.";
                var opened = splitViews.Add(view!.Value);
                if (!opened) splitViews.Remove(view.Value);
                RefreshTerminalStyle(controller.Current?.Id);
                return opened ? "Read-only split opened." : "Read-only split closed.";
            default: return "Operation unavailable.";
        }
        return controller.Message;
    }
}
