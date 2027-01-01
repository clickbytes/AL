using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class SessionTabStrip(StackPanel strip, TabScrolling scrolling, IOpenWindow own, TabChrome chrome,
    TabCpuMonitor cpu, AgentTabStatus agents, SessionTabMenus menus, Func<IOpenWindow, bool> visible)
{
    internal void Render(IReadOnlyList<IOpenWindow> windows)
    {
        strip.Children.Clear();
        Control? shown = null;
        cpu.Sessions.Clear();
        agents.Clear();
        // The tabs of a window are the sessions that it can show. Other windows have tabs of their own.
        var held = own.Place.Sessions.Where(w => w == own || visible(w) && !w.Phases.IsClosing).ToArray();
        var sessions = held.Select(w => new SessionWindowInfo(w.Workspace, w.Screens.Views.Count,
            w == own || !w.Phases.IsRestoringLayout && w.Screens.Views.Count > 0)).ToArray();
        foreach (var (id, current, count, title) in SessionTabsPresenter.Group(sessions, own.Workspace.Id))
        {
            var marker = held.First(w => w.Workspace.Id == id).Workspace.SessionMarkerId;
            var caption = TabChrome.Label(WorkspaceMarkerCaption.Format(title, marker, chrome.Theme.Committed.Name == "Contrast"),
                WorkspaceStyle.FontSize, current ? chrome.Colors.Text : chrome.Colors.Muted,
                current ? FontWeight.SemiBold : FontWeight.Normal);
            caption.MaxWidth = 160;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            var agent = new AgentStateBadge(chrome.Agents);
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { agent, caption } };
            if (count > 0) content.Children.Add(TabChrome.Label($"{count} {(count == 1 ? "screen" : "screens")}",
                11, current ? chrome.Colors.Accent : chrome.Colors.Muted));
            var button = chrome.Button();
            button.Name = $"FullSessionTab_{id:N}";
            button.Content = content;
            button.Padding = new Thickness(10, 0);
            button.Height = 31;
            button.Background = current ? ActiveSessionBackground() : Brushes.Transparent;
            button.BorderBrush = current ? chrome.Colors.Accent : Brushes.Transparent;
            button.BorderThickness = new Thickness(0, 2, 0, 0);
            var hint = $"{title} · {count} {(count == 1 ? "screen" : "screens")}";
            AutomationProperties.SetName(button, hint);
            ToolTip.SetTip(button, hint);
            button.Click += (_, _) => menus.Focus(id);
            var close = chrome.Close("CloseSession", "Close session", 31);
            var row = TabHabits.Attach(button, close, current, () =>
            {
                menus.Close(id);
                return Task.CompletedTask;
            }, () => menus.RenameAsync(id), menus.Create(id));
            var meter = new TabCpuIndicator(row, button) { Caption = hint };
            if (chrome.Theme.Appearance is { } appearance) meter.ApplyAppearance(appearance);
            cpu.Sessions.Add(id, meter);
            strip.Children.Add(meter);
            agents.Add(id, agent, meter, hint, windows);
            if (current) shown = meter;
        }
        scrolling.Keep(shown);
    }

    private IBrush ActiveSessionBackground() =>
        chrome.Theme.Appearance is { ReducedEffects: false } ? new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft,
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = [new GradientStop(chrome.Colors.Selected.Color, 0), new GradientStop(chrome.Colors.Surface.Color, 1)]
        } : chrome.Colors.Selected;
}
