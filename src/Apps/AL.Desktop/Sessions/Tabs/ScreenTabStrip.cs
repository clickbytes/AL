using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class ScreenTabStrip(StackPanel strip, IOpenWindow own, WorkspaceToolHost tools, TabChrome chrome,
    TabCpuMonitor cpu, ScreenTabLabels labels, ScreenTabMenus menus)
{
    internal ScreenRow Row { get; } = new(strip, chrome.Colors.Background, chrome.Colors.Border,
        chrome.Colors.Muted, chrome.Colors.Accent);

    internal void Attach(ICommandRunner commands, ShortcutBindings shortcuts, Action<Control> options)
    {
        Row.NewScreen += async () => await commands.RunAsync(WorkspaceActionIds.NewScreen);
        Row.Options += options;
        _ = new TabReorder(strip, chrome.Colors.Accent, menus.Move);
        shortcuts.HintShortcut(Row.NewScreenButton, ScreenRow.NewScreenName, WorkspaceActionIds.NewScreen);
    }

    internal void Render()
    {
        strip.Children.Clear();
        Control? shown = null;
        labels.Clear();
        cpu.Screens.Clear();
        foreach (var tab in own.Screens.Views)
        {
            bool active = !tools.IsVisible && own.Panes.DisplayedScreen == tab.ViewId;
            var title = TabChrome.Label("", WorkspaceStyle.FontSize, active ? chrome.Colors.Text : chrome.Colors.Muted,
                active ? FontWeight.SemiBold : FontWeight.Normal);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var count = TabChrome.Label("", 11, active ? chrome.Colors.Accent : chrome.Colors.Muted);
            count.Margin = new Thickness(7, 0, 0, 0);
            DockPanel.SetDock(count, Dock.Right);
            var button = chrome.Button();
            button.Name = $"WorkspaceScreen_{tab.ViewId:N}";
            button.Background = Brushes.Transparent;
            button.Height = 23;
            button.MaxWidth = 205;
            button.Padding = new Thickness(12, 0, 10, 0);
            var agent = new AgentStateBadge(chrome.Agents) { Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(agent, Dock.Left);
            button.Content = new DockPanel { Children = { count, agent, title } };
            button.Click += async (_, _) => await own.Navigator.ShowScreenAsync(tab.ViewId);
            var close = chrome.Close("CloseScreen", "Close screen", 23);
            var row = TabHabits.Attach(button, close, active, () => menus.Actions.Close(tab.ViewId),
                () => menus.Actions.Rename(tab.ViewId), menus.Create(tab.ViewId));
            Control content = row;
            if (active)
                content = new Border
                {
                    Name = "ActiveScreenTab", Background = chrome.Colors.Surface, BorderBrush = chrome.Colors.Accent,
                    BorderThickness = new Thickness(0, 2, 0, 0), Child = row
                };
            var meter = new TabCpuIndicator(content, button) { Tag = tab.ViewId };
            if (chrome.Theme.Appearance is { } appearance) meter.ApplyAppearance(appearance);
            cpu.Screens.Add(tab.ViewId, meter);
            labels.Add(tab.ViewId, title, count, agent, meter);
            strip.Children.Add(meter);
            if (active) shown = content;
        }
        Row.KeepInView(shown);
        labels.Update();
    }
}
