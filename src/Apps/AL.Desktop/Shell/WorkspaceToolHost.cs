using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// Application pages share one surface while the workspace retains its active screen.
internal sealed class WorkspaceToolHost : Border
{
    internal const string HomePage = "Home";

    private sealed record Page(Control View, Func<Task>? Enter);
    private readonly Dictionary<string, Page> pages = [];
    private readonly WrapPanel buttons = new();
    private readonly Border page = new();
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush selected;
    internal string? Current { get; private set; }
    internal event Action? Changed;
    internal Func<string, Task<bool>>? CanLeaveAsync { get; set; }
    private bool deciding;

    internal WorkspaceToolHost(IBrush background, IBrush text, IBrush muted, IBrush accent, IBrush selected)
    {
        Background = background;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.selected = selected;
        IsVisible = false;
        Focusable = true;
        Name = "WorkspaceToolHost";
        var back = WorkspaceButtonStyle.CreateOutline("Back to terminal", text, muted, "HomeReturnToTerminal");
        WorkspaceButtonStyle.SetIcon(back, WorkspaceIcon.ArrowLeft);
        AutomationProperties.SetName(back, "Back to terminal");
        ToolTip.SetTip(back, "Back to terminal · Esc");
        back.Click += (_, _) => ReturnToTerminal();
        back.Margin = new Thickness(0, 0, 12, 4);
        DockPanel.SetDock(back, Dock.Left);
        var header = new DockPanel { Margin = new Thickness(12, 8, 12, 6), Children = { back, buttons } };
        DockPanel.SetDock(header, Dock.Top);
        Child = new DockPanel { Children = { header, page } };
    }

    internal void Register(string name, Control page, Func<Task>? enter = null) =>
        pages.Add(name, new Page(page, enter));

    internal async Task<bool> OpenAsync(string name)
    {
        if (!pages.TryGetValue(name, out var registered)) return false;
        if (Current == name)
        {
            Focus();
            return true;
        }
        if (!await SwitchAsync(name)) return false;
        if (registered.Enter is not null) await registered.Enter();
        return true;
    }

    internal void Open(string name) =>
        _ = UiCommand.RunAsync(() => OpenAsync(name), "Open workspace page");

    internal void ReturnToTerminal()
    {
        if (Current is not null) _ = UiCommand.RunAsync(ReturnToTerminalAsync, "Return to terminal");
    }

    internal Task<bool> ReturnToTerminalAsync() => Current is null ? Task.FromResult(true) : SwitchAsync(null);

    internal void Close(string name)
    {
        if (Current == name) ReturnToTerminal();
    }

    private async Task<bool> SwitchAsync(string? name)
    {
        if (deciding) return false;
        if (Current is { } current && CanLeaveAsync is { } guard)
        {
            deciding = true;
            try { if (!await guard(current)) return false; }
            finally { deciding = false; }
        }
        Current = name;
        page.Child = name is null ? null : pages[name].View;
        IsVisible = name is not null;
        RenderTabs();
        Changed?.Invoke();
        if (name is not null) Focus();
        return true;
    }

    private void RenderTabs()
    {
        buttons.Children.Clear();
        foreach (var tool in pages.Keys)
        {
            var active = tool == Current;
            var tab = new Button { Content = tool, Foreground = active ? text : muted, Name = "ToolTab" + tool };
            WorkspaceStyle.Compact(tab);
            tab.Height = WorkspaceStyle.TitleHeight;
            tab.Click += (_, _) => Open(tool);
            buttons.Children.Add(new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 2),
                BorderBrush = active ? accent : Brushes.Transparent,
                Background = active ? selected : Brushes.Transparent,
                Child = tab
            });
        }
    }
}
