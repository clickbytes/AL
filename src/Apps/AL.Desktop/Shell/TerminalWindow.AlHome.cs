using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private TextBlock homeSummary = null!;
    private StackPanel homeOpenSessions = null!;
    private int homeSessionCount;
    private int homeScreenCount;
    private AgentStartButton homeAgent = null!;
    private AgentStartButton welcomeAgent = null!;

    private AgentStartButton BuildAgentStartButton(string name, Button button)
    {
        button.Name = name;
        return new(button, AgentAccounts.Shared.CommandProfiles,
            () => new ScreenOptionsMenu(new ThemeColors(terminal.ColorTheme), currentAppearance),
            profileId => StartAgentAsync(new AgentLaunch(profileId)),
            () => OpenSettingsTargetAsync(new SettingsTarget("agents")));
    }

    private void ShowAgentStartChoices()
    {
        homeAgent.Refresh();
        welcomeAgent.Refresh();
    }

    private void ToggleAlHome()
    {
        if (tools.IsVisible) tools.ReturnToTerminal();
        else _ = tools.OpenAsync(WorkspaceToolHost.HomePage);
    }

    private Control BuildAlHomePage()
    {
        homeSummary = Label("", WorkspaceStyle.FontSize, Muted);
        homeSummary.TextWrapping = TextWrapping.Wrap;
        homeOpenSessions = new StackPanel { Spacing = 6 };
        var actions = new WrapPanel();
        AddAction("New session", WorkspaceIcon.Plus, NewSessionAsync);
        homeAgent = BuildAgentStartButton("HomeStartAgent", WorkspaceButtonStyle.CreateOutline("", Text, ThemeBorder));
        homeAgent.Button.Margin = new Thickness(0, 0, 6, 6);
        actions.Children.Add(homeAgent.Button);
        AddAction("Browse Sessions", WorkspaceIcon.Sessions, OpenSessionCatalogAsync);
        AddAction("Restore", WorkspaceIcon.LayoutRestore, OpenMainLayoutAsync);
        if (PreviewFeatures.ExtensionsEnabled)
            AddAction("Extensions", WorkspaceIcon.Extensions, ChooseExtensionsAsync);
        AddAction("Connections", WorkspaceIcon.Plug, OpenConnectionsAsync);
        return new ScrollViewer
        {
            Content = new StackPanel
            {
                MaxWidth = 960,
                Margin = new Thickness(24, 10, 24, 24),
                Spacing = 12,
                Children =
                {
                    Label("AL Home", 24, Text, FontWeight.SemiBold),
                    homeSummary,
                    actions,
                    WorkspaceStyle.SectionHeading("Open sessions", Accent),
                    homeOpenSessions
                }
            }
        };

        void AddAction(string label, WorkspaceIcon icon, Func<Task> invoke)
        {
            var button = WorkspaceButtonStyle.CreateOutline(label, Text, ThemeBorder);
            WorkspaceButtonStyle.SetIcon(button, icon);
            button.Margin = new Thickness(0, 0, 6, 6);
            button.Click += async (_, _) => await invoke();
            actions.Children.Add(button);
        }
    }

    private void RefreshAlHomeSummary()
    {
        var host = controller.Connected
            ? $" · {controller.Sessions.Count(session => !session.Exited)} live terminals on this host"
            : " · host unavailable";
        homeSummary.Text = $"{homeSessionCount} sessions · {homeScreenCount} screens" + host;
    }

    private void RefreshAlHomePage()
    {
        var open = OpenSessionWindows().Where(window => window.tabs.Views.Count > 0)
            .GroupBy(window => window.Workspace.Id).ToArray();
        homeSessionCount = open.Length;
        homeScreenCount = open.Sum(group => group.Sum(window => window.tabs.Views.Count));
        RefreshAlHomeSummary();
        homeOpenSessions.Children.Clear();
        if (open.Length == 0)
        {
            homeOpenSessions.Children.Add(Label("No open screens. Browse saved sessions to resume work.",
                WorkspaceStyle.FontSize, Muted));
            return;
        }

        foreach (var group in open)
        {
            var window = group.First();
            var session = window.Workspace;
            var count = group.Sum(item => item.tabs.Views.Count);
            var button = new Button
            {
                Content = $"{session.DisplayName ?? "Session"} · {count} {(count == 1 ? "screen" : "screens")}",
                HorizontalAlignment = HorizontalAlignment.Left
            };
            WorkspaceStyle.OutlineAction(button, Text, ThemeBorder);
            WorkspaceButtonStyle.SetIcon(button, WorkspaceIcon.Sessions);
            button.Click += (_, _) => FocusOpenSession(session.Id);
            homeOpenSessions.Children.Add(button);
        }
    }
}
