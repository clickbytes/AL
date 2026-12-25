using AL.Agents;
using AL.Desktop;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

/// <summary>A row of the account menu starts on click and Enter, and opens its submenu otherwise.</summary>
internal static class AccountMenuChecks
{
    private const string Folder = @"C:\work";

    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        var anchor = new Button { Content = "Accounts" };
        var window = new Window { Width = 900, Height = 580, Content = anchor };
        try
        {
            window.Show();
            var profile = new AgentProfile(Guid.NewGuid(), "Work", "claude",
                new ConfigDirectoryAccount(Path.GetTempPath()));
            var states = new AgentSignInStates(AgentCatalog.BuiltIn, new AgentSignInChecks(AgentCatalog.BuiltIn,
                (_, _) => Task.FromResult(new RememberedApproval(null))));
            var started = new List<AgentLaunch>();
            var actions = new AccountMenuActions(launch =>
            {
                started.Add(launch);
                return Task.CompletedTask;
            }, _ => Task.CompletedTask, () => Task.CompletedTask, () => Task.CompletedTask);

            MenuFlyout Open(params AgentProfile[] profiles)
            {
                var menu = new MenuFlyout();
                new AccountMenu(profiles, account => $"Claude Code · {account.Name}", states,
                    _ => Task.FromResult<string?>(Folder), actions).Fill(menu.Items);
                FlyoutBase.SetAttachedFlyout(anchor, menu);
                menu.ShowAt(anchor);
                Flush(window);
                return menu;
            }

            var empty = Open();
            Expect(empty.Items.OfType<MenuItem>().Select(AutomationProperties.GetName)
                    .SequenceEqual([AccountMenu.AddLabel, AccountMenu.ManageLabel]) && empty.Items.Count == 2,
                "Without accounts the menu holds other entries.");
            empty.Hide();

            var (flyout, row) = Row(Open(profile));
            Wait(window, () => AutomationProperties.GetName(row) == "Claude Code · Work — needs approval" &&
                AutomationProperties.GetHelpText(row) == Folder, "The row shows no state or folder.");
            Expect(row.Items.OfType<MenuItem>().Select(AutomationProperties.GetName).SequenceEqual(
                    [AccountMenu.OtherFolderLabel, AccountMenu.ResumeLabel, AccountMenu.ShellLabel]),
                "The submenu of a row is incomplete.");
            row.Focus(NavigationMethod.Tab);
            Press(window, Key.Right, PhysicalKey.ArrowRight);
            Expect(row.IsSubMenuOpen && started.Count == 0, "The Right arrow did not open the submenu.");
            flyout.Hide();
            Flush(window);

            (flyout, row) = Row(Open(profile));
            Wait(window, () => AutomationProperties.GetHelpText(row) == Folder, "The row shows no folder.");
            row.Focus(NavigationMethod.Tab);
            Press(window, Key.Enter, PhysicalKey.Enter);
            Expect(!flyout.IsOpen && started is [{ Folder: Folder, AskFolder: false }],
                "Enter did not start in the folder of the row and close the menu.");

            (flyout, row) = Row(Open(profile));
            Wait(window, () => AutomationProperties.GetHelpText(row) == Folder, "The row shows no folder.");
            Click(window, row, row.Bounds.Width / 3);
            Expect(!flyout.IsOpen && started.Count == 2, "A click on a row did not start and close the menu.");

            (flyout, row) = Row(Open(profile));
            Click(window, row, row.Bounds.Width - 8);
            Expect(flyout.IsOpen && row.IsSubMenuOpen && started.Count == 2, "The arrow of a row did not open the submenu.");
            flyout.Hide();
            Flush(window);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static (MenuFlyout, MenuItem) Row(MenuFlyout menu) => (menu, menu.Items.OfType<MenuItem>().First());

    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, "");
        window.KeyRelease(key, RawInputModifiers.None, physical, "");
        Flush(window);
    }

    private static void Click(Window window, MenuItem row, double x)
    {
        var owner = TopLevel.GetTopLevel(row)!;
        var at = row.TranslatePoint(new Point(x, row.Bounds.Height / 2), owner)!.Value;
        owner.MouseMove(at);
        owner.MouseDown(at, MouseButton.Left);
        owner.MouseUp(at, MouseButton.Left);
        Flush(window);
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Wait(Window window, Func<bool> done, string message)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            Flush(window);
            if (done()) return;
            Thread.Sleep(5);
        } while (timer.Elapsed < TimeSpan.FromSeconds(10));
        throw new InvalidOperationException(message);
    }

    private static void Expect(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
