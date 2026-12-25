using AL.Agents;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>What the entries of an account menu do. A menu that opens no shell has no shell entry.</summary>
internal sealed record AccountMenuActions(Func<AgentLaunch, Task> Start, Func<Guid, Task>? OpenShell,
    Func<Task> AddAccount, Func<Task> ManageAccounts);

/// <summary>
/// The one list of agent accounts in a menu. A row starts its agent on click or Enter, in the folder that it shows.
/// The other ways to start it are in its submenu.
/// </summary>
internal sealed class AccountMenu(IReadOnlyList<AgentProfile> profiles, Func<AgentProfile, string> label,
    AgentSignInStates states, Func<Guid, Task<string?>> folder, AccountMenuActions actions)
{
    internal const string AddLabel = "Add agent account…";
    internal const string ManageLabel = "Manage accounts…";
    internal const string OtherFolderLabel = "Start in another folder…";
    internal const string ResumeLabel = "Resume a conversation…";
    internal const string ShellLabel = "Open shell with this account";
    internal const string NoFolder = "asks for a folder";

    // The arrow at the end of a row opens the submenu.
    private const double ArrowWidth = 32;

    internal static string Direction(WorkspaceAxis axis) =>
        axis == WorkspaceAxis.Horizontal ? "Split right" : "Split down";

    internal static string State(AgentSignIn signIn) => signIn switch
    {
        { Note: AgentSignInNote.NotApproved or AgentSignInNote.ApprovalChanged } => "needs approval",
        { State: AgentSignInState.SignedIn } => "signed in",
        { State: AgentSignInState.SignedOut } => "not signed in",
        _ => "not checked"
    };

    internal void Fill(ItemCollection items, bool enabled = true)
    {
        foreach (var profile in profiles) items.Add(Row(profile, enabled));
        if (profiles.Count > 0) items.Add(new Separator());
        items.Add(Entry(AddLabel, WorkspaceIcon.Plus, actions.AddAccount));
        items.Add(Entry(ManageLabel, WorkspaceIcon.Settings, actions.ManageAccounts));
    }

    private MenuItem Row(AgentProfile profile, bool enabled)
    {
        var title = new TextBlock { TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, MaxWidth = 360 };
        var place = new TextBlock
        {
            Text = " ", FontSize = WorkspaceStyle.FontSize - 1, Opacity = 0.75, MaxWidth = 360,
            TextTrimming = Avalonia.Media.TextTrimming.PrefixCharacterEllipsis
        };
        var row = new MenuItem
        {
            Header = new StackPanel { Children = { title, place } }, Icon = WorkspaceStyle.Icon(WorkspaceIcon.Terminal),
            IsEnabled = enabled, CornerRadius = new CornerRadius(0), FontSize = WorkspaceStyle.FontSize
        };
        string? shown = null;

        void ShowState()
        {
            title.Text = $"{label(profile)} — {State(states.LastKnown(profile.Id))}";
            AutomationProperties.SetName(row, title.Text);
            ToolTip.SetTip(row, shown is null ? title.Text : $"{title.Text}\n{shown}");
        }

        async Task ShowFolderAsync()
        {
            shown = await folder(profile.Id);
            place.Text = shown ?? NoFolder;
            AutomationProperties.SetHelpText(row, place.Text);
            ShowState();
        }

        void Follow(Guid id)
        {
            if (id == profile.Id) ShowState();
        }

        ShowState();
        // Only a row that is shown checks its account and looks for its folder.
        row.AttachedToVisualTree += (_, _) =>
        {
            states.Changed += Follow;
            ShowState();
            _ = UiCommand.RunAsync(() => states.RefreshStaleAsync(profile), "Check agent sign-in");
            _ = UiCommand.RunAsync(ShowFolderAsync, "Find the agent folder");
        };
        row.DetachedFromVisualTree += (_, _) => states.Changed -= Follow;

        row.Items.Add(Entry(OtherFolderLabel, WorkspaceIcon.FolderOpen,
            () => actions.Start(new AgentLaunch(profile.Id, AskFolder: true))));
        row.Items.Add(Entry(ResumeLabel, WorkspaceIcon.Resume,
            () => actions.Start(new AgentLaunch(profile.Id, AgentStartMode.PickConversation, Folder: shown))));
        if (actions.OpenShell is { } shell)
            row.Items.Add(Entry(ShellLabel, WorkspaceIcon.Terminal, () => shell(profile.Id)));
        StartOnClickAndEnter(row, () => actions.Start(new AgentLaunch(profile.Id, Folder: shown)));
        return row;
    }

    // Avalonia opens the submenu of an item on click and Enter and raises no Click for it. The row raises its own.
    // Hover, the Right arrow key and the arrow of the row still open the submenu.
    private static void StartOnClickAndEnter(MenuItem row, Func<Task> start)
    {
        row.Click += async (_, e) =>
        {
            // The clicks of the submenu entries pass through the row.
            if (ReferenceEquals(e.Source, row)) await start();
        };
        row.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || !ReferenceEquals(e.Source, row)) return;
            e.Handled = true;
            Choose(row);
        };
        row.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            // The submenu is in another visual tree, so its entries do not count as the row.
            if (e.InitialPressMouseButton != MouseButton.Left || e.Source is not Visual source ||
                !(ReferenceEquals(source, row) || row.IsVisualAncestorOf(source))) return;
            var at = e.GetPosition(row);
            if (!new Rect(row.Bounds.Size).Contains(at) || at.X >= row.Bounds.Width - ArrowWidth) return;
            e.Handled = true;
            Choose(row);
        }, handledEventsToo: true);
    }

    private static void Choose(MenuItem row)
    {
        row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        row.GetLogicalAncestors().OfType<MenuBase>().FirstOrDefault()?.Close();
    }

    private static MenuItem Entry(string title, WorkspaceIcon icon, Func<Task> run)
    {
        var entry = new MenuItem
        {
            Header = title, Icon = WorkspaceStyle.Icon(icon), CornerRadius = new CornerRadius(0),
            FontSize = WorkspaceStyle.FontSize
        };
        AutomationProperties.SetName(entry, title);
        entry.Click += async (_, _) => await run();
        return entry;
    }
}
