using AL.Commands;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace AL.Desktop;

/// <summary>
/// The way to a first agent on an empty page. It offers the saved accounts, and without one it leads to the page
/// that adds them.
/// </summary>
internal sealed class AgentStartButton
{
    internal const string StartLabel = "Start agent…";
    internal const string AddLabel = "Add agent account…";

    private readonly TextBlock label = new() { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    private readonly Func<IReadOnlyList<AgentCommandProfile>> accounts;

    internal Button Button { get; }

    internal AgentStartButton(Button button, Func<IReadOnlyList<AgentCommandProfile>> accounts,
        Func<ScreenOptionsMenu> menu, Func<Guid, Task> start, Func<Task> addAccount)
    {
        Button = button;
        this.accounts = accounts;
        button.Content = WorkspaceButtonStyle.WithIcon(label, WorkspaceIcon.Plug);
        button.Click += async (_, _) =>
        {
            var offered = accounts();
            if (offered.Count == 0)
            {
                await addAccount();
                return;
            }
            var choices = menu();
            foreach (var account in offered)
            {
                var title = $"{account.AdapterName} · {account.ProfileName}";
                var item = choices.AddAction(title, WorkspaceIcon.Terminal);
                ScreenOptionsMenu.ShowTrimmed(item, title);
                AutomationProperties.SetName(item, title);
                item.Click += async (_, _) => await start(account.ProfileId);
            }
            FlyoutBase.SetAttachedFlyout(button, choices);
            FlyoutBase.ShowAttachedFlyout(button);
        };
        Refresh();
    }

    internal void Refresh()
    {
        label.Text = accounts().Count == 0 ? AddLabel : StartLabel;
        AutomationProperties.SetName(Button, label.Text);
    }
}
