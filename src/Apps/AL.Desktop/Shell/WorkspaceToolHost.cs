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

    private sealed record Page(Control View, Func<Task>? Enter, bool Overlay = false);
    private readonly DockPanel header;
    private readonly IBrush pageBackground;
    internal bool IsOverlay => Current is { } name && pages[name].Overlay;
    private readonly Dictionary<string, Page> pages = [];
    private readonly WrapPanel buttons = new();
    private readonly Border page = new();
    private readonly Button back;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush selected;
    internal string? Current { get; private set; }
    internal event Action? Changed;
    /// <summary>False while there is no terminal behind the pages to go back to.</summary>
    internal Func<bool> CanReturnToTerminal { get; set; } = static () => true;
    internal WorkspaceToolHost(IBrush background, IBrush text, IBrush muted, IBrush accent, IBrush selected)
    {
        Background = pageBackground = background;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.selected = selected;
        IsVisible = false;
        Focusable = true;
        Name = "WorkspaceToolHost";
        back = WorkspaceButtonStyle.CreateOutline("Back to terminal", text, muted, "HomeReturnToTerminal");
        WorkspaceButtonStyle.SetIcon(back, WorkspaceIcon.ArrowLeft);
        AutomationProperties.SetName(back, "Back to terminal");
        ToolTip.SetTip(back, "Back to terminal · Esc");
        back.Click += (_, _) => Leave();
        back.Margin = new Thickness(0, 0, 12, 4);
        DockPanel.SetDock(back, Dock.Left);
        header = new DockPanel { Margin = new Thickness(12, 8, 12, 6), Children = { back, buttons } };
        DockPanel.SetDock(header, Dock.Top);
        Child = new DockPanel { Children = { header, page } };
    }

    internal void Register(string name, ToolPage page, Func<Task>? enter = null)
    {
        if (!ToolPageCatalog.All.Any(entry => entry.Name == name))
            throw new ArgumentException($"{name} is not a tool page.", nameof(name));
        pages.Add(name, new Page(page, enter));
    }

    internal async Task<bool> OpenAsync(string name)
    {
        if (!pages.TryGetValue(name, out var registered)) return false;
        if (Current == name)
        {
            Focus();
            return true;
        }
        Switch(name);
        if (registered.Enter is not null) await registered.Enter();
        return true;
    }

    internal void RegisterOverlay(string name, Control content, Func<Task> enter) =>
        pages.Add(name, new Page(content, enter, Overlay: true));

    internal void Open(string name) =>
        _ = UiCommand.RunAsync(() => OpenAsync(name), "Open tool page");

    internal void ReturnToTerminal()
    {
        if (Current is not null) Switch(null);
    }

    /// <summary>The person asks to leave the page. ReturnToTerminal is for a screen that is about to show.</summary>
    internal void Leave()
    {
        if (CanReturnToTerminal()) ReturnToTerminal();
        else if (IsOverlay) Open(HomePage);
    }

    internal void Close(string name)
    {
        if (Current == name) Leave();
    }

    internal void RefreshReturn() => back.IsVisible = CanReturnToTerminal();

    private void Switch(string? name)
    {
        Current = name;
        header.IsVisible = !IsOverlay;
        Background = IsOverlay ? Brushes.Transparent : pageBackground;
        ZIndex = IsOverlay ? 1 : 0;
        page.Child = name is null ? null : pages[name].View;
        IsVisible = name is not null;
        if (!IsOverlay) RenderTabs();
        RefreshReturn();
        Changed?.Invoke();
        if (name is not null) Focus();
    }

    private void RenderTabs()
    {
        buttons.Children.Clear();
        foreach (var (tool, icon) in ToolPageCatalog.All)
        {
            if (!pages.ContainsKey(tool)) continue;
            var active = tool == Current;
            var tab = new Button
            {
                Name = "ToolTab" + tool, Foreground = active ? text : muted,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children = { WorkspaceStyle.Icon(icon), new TextBlock { Text = tool, VerticalAlignment = VerticalAlignment.Center } }
                }
            };
            AutomationProperties.SetName(tab, tool);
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
