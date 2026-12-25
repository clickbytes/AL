using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace AL.Desktop;

/// <summary>
/// The way to a first agent on an empty page. It opens the account menu, and without an account it leads to the form
/// that adds one.
/// </summary>
internal sealed class AgentStartButton
{
    internal const string StartLabel = "Start agent…";

    private readonly TextBlock label = new() { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    private readonly Func<bool> hasAccounts;

    internal Button Button { get; }

    internal AgentStartButton(Button button, Func<bool> hasAccounts, Func<ScreenOptionsMenu> menu,
        Func<Task> addAccount)
    {
        Button = button;
        this.hasAccounts = hasAccounts;
        button.Content = WorkspaceButtonStyle.WithIcon(label, WorkspaceIcon.Plug);
        button.Click += async (_, _) =>
        {
            if (!hasAccounts())
            {
                await addAccount();
                return;
            }
            FlyoutBase.SetAttachedFlyout(button, menu());
            FlyoutBase.ShowAttachedFlyout(button);
        };
        Refresh();
    }

    internal void Refresh()
    {
        label.Text = hasAccounts() ? StartLabel : AccountMenu.AddLabel;
        AutomationProperties.SetName(Button, label.Text);
    }
}
