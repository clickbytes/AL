using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using AL.Agents;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>Account labels on pane headers and session lists, and the account entries of the new screen menu.</summary>
internal static class AgentAccountLabelChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string LongName = "Delivery account with a very long name 0123456789 abcdef ghij";

    internal static void Run(Action<Window, double> setScaling)
    {
        var file = AgentProfileLocation.Resolve();
        if (!file.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The account label test requires an isolated profile file.");
        var root = Directory.CreateTempSubdirectory("al-account-labels-");
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        var store = new AgentProfileStore(file);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        TerminalWindow? second = null;
        var split = default(WorkspacePaneView);
        try
        {
            foreach (var profile in store.List()) store.Remove(profile);
            var work = store.Attach("Work_main", "claude", Folder("claude"));
            var delivery = store.Attach(LongName, "codex", Folder("codex"));
            var agent = new SessionInfo(Guid.NewGuid(), "claude", 12101, 1, 1, true, false);
            var shell = new SessionInfo(Guid.NewGuid(), "pwsh", 12102, 1, 1, true, false);
            const string workLabel = "Claude Code · Work_main";
            var longLabel = $"Codex · {LongName}";

            window.Show();
            CheckStartPages(setScaling, [workLabel, longLabel]);
            var state = (WindowPaneState)typeof(TerminalWindow).GetField("paneState", Members)!.GetValue(window)!;
            SetCurrent(window.Controller, agent);
            typeof(SessionController).GetProperty("Sessions")!.SetValue(window.Controller, new[] { agent, shell });
            window.RefreshInventory([agent, shell], agent, connected: true);
            var screen = state.DisplayedScreen ?? throw new InvalidOperationException("No screen.");
            var primary = new WorkspacePane(screen, agent.Id);
            var other = new WorkspacePane(Guid.NewGuid(), shell.Id);
            if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, primary, other),
                    primary.PaneId, out var layout))
                throw new InvalidOperationException("Invalid split fixture.");
            var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", Members)!.CreateDelegate<Action<Guid>>(window);
            split = new WorkspacePaneView(other, activate, TerminalTheme.Carbon);
            typeof(TerminalWindow).GetMethod("ConfigurePaneMenu", Members)!.Invoke(window, [other, split]);
            state.Views.Add(other.PaneId, split);
            SetCurrent(split.Controller, shell);
            typeof(TerminalWindow).GetMethod("ShowPaneLayout", Members)!.Invoke(window, [layout]);
            AgentSessionProfiles.Shared.Replace([new(agent.Id, work.Id), new(shell.Id, delivery.Id)]);
            var header = (PaneHeader)typeof(TerminalWindow).GetField("primaryPaneHeader", Members)!.GetValue(window)!;
            Wait(window, () => Title(header, workLabel) is not null, "The primary header shows no account.");

            Click(window, "ToggleSessionOverview");
            foreach (var scale in new[] { 1.0, 1.5, 2.0 })
            {
                setScaling(window, scale);
                foreach (var width in new[] { 1100, 740 })
                {
                    window.Width = width;
                    Flush(window);
                    ExpectTitle(header, workLabel, agent.ProcessId);
                    ExpectTitle(split.Header, $"PowerShell 7 · {longLabel}", shell.ProcessId);
                    var entries = window.GetVisualDescendants().OfType<Button>()
                        .Where(button => button.Name?.StartsWith("OverviewPane_") == true)
                        .Select(button => AutomationProperties.GetName(button)!).ToArray();
                    if (width == 1100 && !(entries.Any(name => name.StartsWith(workLabel + " · ")) &&
                            entries.Any(name => name.Contains(longLabel))))
                        throw new InvalidOperationException("The explorer misses an account: " + string.Join(" | ", entries));
                    // In a narrow window the explorer covers the first pane, so the picture is taken without it.
                    if (width == 740) Click(window, "ToggleSessionOverview");
                    ExpectTitle(header, workLabel, agent.ProcessId);
                    Capture(window, scale, $"panes-{width}");
                    if (width == 740) Click(window, "ToggleSessionOverview");
                }
            }
            window.Width = 900;
            setScaling(window, 1.0);
            Click(window, "OverviewHostToggle");
            // The terminal list is filled only for a known host, so the rows are built as its presenter does.
            var view = window.GetVisualDescendants().OfType<SessionOverviewView>().Single();
            view.Update(new SessionOverviewPresenter().Rows([agent, shell], Guid.NewGuid(), true, null, _ => null),
                connected: true, canOpenSession: true);
            Flush(window);
            var list = window.GetVisualDescendants().OfType<ListBox>().Single(box => box.Name == "SessionOverviewList");
            var listed = list.Items.Cast<object>().Select(item => item!.ToString()!).ToArray();
            if (!listed.Any(item => item.StartsWith(workLabel)) || !listed.Any(item => item.Contains(longLabel)))
                throw new InvalidOperationException("The terminal list misses an account: " + string.Join(" | ", listed));
            Capture(window, 1.0, "terminal-list");
            Click(window, "OverviewHostToggle");
            Click(window, "ToggleSessionOverview");

            CheckSplitMenus(window, split, setScaling, [workLabel, longLabel]);

            // Another window attached to the same session shows the same label.
            second = new TerminalWindow(diagnostic: true) { Width = 740, Height = 440 };
            second.Show();
            SetCurrent(second.Controller, agent);
            second.RefreshInventory([agent], agent, connected: true);
            var secondHeader = (PaneHeader)typeof(TerminalWindow).GetField("primaryPaneHeader", Members)!.GetValue(second)!;
            Wait(second, () => Title(secondHeader, workLabel) is not null, "The second window shows no account.");

            var renamed = store.Rename(work, "Renamed");
            Reload();
            Wait(window, () => Title(header, "Claude Code · Renamed") is not null &&
                Title(secondHeader, "Claude Code · Renamed") is not null, "A rename did not reach the open panes.");

            CheckMenu(window, setScaling, longLabel);

            store.Remove(renamed);
            Reload();
            Wait(window, () => Title(header, "Unknown account") is not null, "A deleted profile has no label.");
            Capture(window, 1.0, "deleted-account");
            foreach (var profile in store.List()) store.Remove(profile);
            Reload();
            CheckStartPages(setScaling, []);
            Close();
            root.Delete(recursive: true);
        }
        catch
        {
            Close();
            Console.WriteLine($"Account label test files kept: {root.FullName} and {file}");
            throw;
        }
        finally
        {
            AgentSessionProfiles.Shared.Replace([]);
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        Console.WriteLine("PASS account labels on headers and lists and the account menu at 100%, 150% and 200%");

        string Folder(string name) => Directory.CreateDirectory(Path.Combine(root.FullName, name)).FullName;

        void Reload() => _ = AgentAccounts.Shared.ReloadAsync();

        void Close()
        {
            second?.Close();
            if (split is not null) SetCurrent(split.Controller, null);
            SetCurrent(window.Controller, null);
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The empty workspace and AL Home lead to a first agent, with saved accounts and without one.
    private static void CheckStartPages(Action<Window, double> setScaling, string[] accounts)
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 740, Height = 500 };
        try
        {
            window.Show();
            var expected = accounts.Length == 0 ? "Add agent account…" : "Start agent…";
            var kind = accounts.Length == 0 ? "no-account" : "accounts";
            foreach (var (name, view) in new[] { ("WelcomeStartAgent", "start-welcome"), ("HomeStartAgent", "start-home") })
            {
                if (name == "HomeStartAgent")
                {
                    // The headless window delivers keys only to a focused control.
                    window.GetVisualDescendants().OfType<Button>().First(button => button.Name == "WelcomeStartAgent")
                        .Focus(NavigationMethod.Tab);
                    window.KeyPress(Key.H, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.H, "");
                    Flush(window);
                }
                Button? Offer() => window.GetVisualDescendants().OfType<Button>()
                    .SingleOrDefault(button => button.Name == name && button.IsEffectivelyVisible);
                Wait(window, () => Offer() is { } shown && AutomationProperties.GetName(shown) == expected,
                    $"{name} does not say {expected}");
                var offer = Offer()!;
                foreach (var theme in TerminalTheme.All)
                foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
                {
                    VisualConsistencyChecks.SetTheme(window, theme);
                    setScaling(window, scale);
                    Flush(window);
                    var origin = offer.TranslatePoint(default, window)!.Value;
                    if (offer.Bounds.Width <= 0 || origin.X < 0 || origin.Y < 0 ||
                        origin.X + offer.Bounds.Width > window.ClientSize.Width + 1 ||
                        origin.Y + offer.Bounds.Height > window.ClientSize.Height + 1)
                        throw new InvalidOperationException($"Clipped {name} in {theme.Name} at {scale}: {origin} {offer.Bounds}");
                    if (scale == 1.0 && theme.Name is "Carbon" or "Paper")
                        VisualConsistencyChecks.Capture(window, theme, scale, $"{view}-{kind}");
                }
                VisualConsistencyChecks.SetTheme(window, TerminalTheme.Carbon);
                setScaling(window, 1.0);
                if (accounts.Length == 0) continue;
                offer.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Flush(window);
                var menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(offer)!;
                var listed = menu.Items.OfType<MenuItem>().Select(AutomationProperties.GetName).ToArray();
                if (!menu.IsOpen || !listed.Order().SequenceEqual(accounts.Order()))
                    throw new InvalidOperationException($"{name} does not offer the accounts (open: {menu.IsOpen}): {string.Join(" | ", listed)}");
                menu.Hide();
                Flush(window);
            }
            if (accounts.Length > 0) return;
            Click(window, "HomeStartAgent");
            Wait(window, () => window.GetVisualDescendants().OfType<AgentAccountsView>()
                .Any(page => page.IsEffectivelyVisible), "Without an account the button does not open the accounts page.");
        }
        finally
        {
            VisualConsistencyChecks.SetTheme(window, TerminalTheme.Carbon);
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The accounts are offered by the split buttons, by the pane menu of a narrow header and by the pane's own menu.
    private static void CheckSplitMenus(TerminalWindow window, WorkspacePaneView pane, Action<Window, double> setScaling,
        string[] accounts)
    {
        window.Width = 1100;
        window.Height = 580;
        foreach (var scale in new[] { 1.0, 1.5, 2.0 })
        {
            setScaling(window, scale);
            Flush(window);
            foreach (var direction in new[] { "Split right", "Split down" })
            {
                var button = pane.Header.GetVisualDescendants().OfType<Button>()
                    .Single(item => AutomationProperties.GetName(item) == direction);
                button.RaiseEvent(new ContextRequestedEventArgs());
                var menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(button)!;
                Wait(window, () => menu.Items.OfType<MenuItem>().All(item => item.IsEffectivelyVisible && item.Bounds.Width > 0),
                    $"{direction} shows no entries at {scale} (header attached: {pane.Header.IsAttachedToVisualTree()}, " +
                    $"visible: {pane.Header.IsEffectivelyVisible}, open: {menu.IsOpen}).");
                var names = menu.Items.OfType<MenuItem>().Select(AutomationProperties.GetName).OfType<string>().ToArray();
                if (!names.Order().SequenceEqual(accounts.Select(account => $"{direction} with {account}").Order()))
                    throw new InvalidOperationException($"{direction} offers: {string.Join(" | ", names)}");
                foreach (var item in menu.Items.OfType<MenuItem>())
                {
                    if (TopLevel.GetTopLevel(item) is not { } owner || item.TranslatePoint(default, owner) is not { } origin)
                        throw new InvalidOperationException($"{direction} does not show {item.Header} at {scale} (open: {menu.IsOpen}, " +
                            $"parents: {string.Join(" < ", item.GetVisualAncestors().Select(parent => parent.GetType().Name))}).");
                    if (origin.X < 0 || origin.Y < 0 || item.Bounds.Width <= 0 ||
                        origin.X + item.Bounds.Width > owner.ClientSize.Width + 1 ||
                        origin.Y + item.Bounds.Height > owner.ClientSize.Height + 1)
                        throw new InvalidOperationException($"Clipped {direction} entry at {scale}: {origin} {item.Bounds}");
                }
                foreach (var border in menu.Items.OfType<MenuItem>().First().GetVisualAncestors().OfType<Border>())
                    border.BoxShadow = default;
                if (direction == "Split right") Capture(window, scale, "split-menu");
                menu.Hide();
                Flush(window);
            }
        }
        setScaling(window, 1.0);
        var context = pane.ContextMenu!;
        context.Open(pane);
        Flush(window);
        var agents = context.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Split with agent"));
        var offered = agents.Items.OfType<MenuItem>().ToArray();
        if (!offered.Select(AutomationProperties.GetName).Order().SequenceEqual(accounts.Order()) ||
            offered.Any(item => !item.Items.OfType<MenuItem>().Select(entry => entry.Header as string)
                .SequenceEqual(["Split right", "Split down"])))
            throw new InvalidOperationException("The pane menu does not offer each account in both directions.");
        context.Close();
        Flush(window);
    }

    private static void CheckMenu(TerminalWindow window, Action<Window, double> setScaling, string longLabel)
    {
        // The entries are enabled only with a host. No call is made, so an empty connection is enough.
        var host = typeof(SessionController).GetField("host", Members)!.GetValue(window.Controller)!;
        var current = host.GetType().GetProperty("Current", Members)!;
        var shells = typeof(SessionController).GetProperty("Shells")!;
        // The empty connection cannot resize, so the pane must not be the writer of its session meanwhile.
        var attachment = typeof(SessionController).GetField("state", Members)!.GetValue(window.Controller)!;
        var frameEpoch = attachment.GetType().GetField("frameEpoch", Members)!;
        var writerEpoch = frameEpoch.GetValue(attachment);
        frameEpoch.SetValue(attachment, -1L);
        current.SetValue(host, new Connection((AL.Session.Client.SessionClient)
            RuntimeHelpers.GetUninitializedObject(typeof(AL.Session.Client.SessionClient))));
        shells.SetValue(window.Controller, new[] { "pwsh" });
        try
        {
            var anchor = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "NewTabOptions");
            foreach (var scale in new[] { 1.0, 1.5, 2.0 })
            {
                setScaling(window, scale);
                typeof(TerminalWindow).GetMethod("ShowNewTabOptions", Members)!.Invoke(window, [anchor]);
                Flush(window);
                var menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(anchor)!;
                var entry = menu.Items.OfType<MenuItem>()
                    .Single(item => AutomationProperties.GetName(item) == longLabel);
                var actions = entry.Items.OfType<MenuItem>().ToArray();
                if (!entry.IsEnabled || !actions.Select(AutomationProperties.GetName).SequenceEqual(
                        [$"Start {longLabel}", $"Open shell with {longLabel}",
                            $"Split right with {longLabel}", $"Split down with {longLabel}"]))
                    throw new InvalidOperationException("The account entry is incomplete.");
                entry.Focus(NavigationMethod.Tab);
                window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, "");
                window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, "");
                Flush(window);
                if (!entry.IsSubMenuOpen || !actions[0].IsEffectivelyVisible)
                    throw new InvalidOperationException("The keyboard did not open the account entry.");
                foreach (var control in actions.Prepend(entry))
                {
                    var owner = TopLevel.GetTopLevel(control)!;
                    var origin = control.TranslatePoint(default, owner)!.Value;
                    if (origin.X < 0 || origin.Y < 0 || control.Bounds.Width <= 0 ||
                        origin.X + control.Bounds.Width > owner.ClientSize.Width + 1 ||
                        origin.Y + control.Bounds.Height > owner.ClientSize.Height + 1)
                        throw new InvalidOperationException($"Clipped account entry at {scale}: {origin} {control.Bounds}");
                }
                // Above 100% the bitmap renderer draws a shadowed popup at the wrong scale, so the picture has no shadow.
                foreach (var border in entry.GetVisualAncestors().OfType<Border>()) border.BoxShadow = default;
                Capture(window, scale, "menu");
                menu.Hide();
                Flush(window);
            }
            setScaling(window, 1.0);
        }
        finally
        {
            current.SetValue(host, null);
            frameEpoch.SetValue(attachment, writerEpoch);
            shells.SetValue(window.Controller, Array.Empty<string>());
        }
    }

    private static TextBlock? Title(PaneHeader header, string text) =>
        header.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(block => block.Text == text);

    private static void ExpectTitle(PaneHeader header, string text, int pid)
    {
        var title = Title(header, text) ?? throw new InvalidOperationException("Header title missing: " + text);
        var full = $"{text} · PID {pid}";
        if (title.Bounds.Width <= 0 || title.Bounds.Right > header.Bounds.Width + 1 ||
            (string?)ToolTip.GetTip(title) != full || AutomationProperties.GetName(title) != full)
            throw new InvalidOperationException($"Unexpected header title '{text}' at {title.Bounds} in {header.Bounds}.");
    }

    private static void Click(Window window, string name)
    {
        window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == name)
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Flush(window);
    }

    private static void SetCurrent(SessionController controller, SessionInfo? session)
    {
        var attachment = typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
        attachment.GetType().GetProperty("Current", Members)!.SetValue(attachment, session);
        if (session is null) return;
        // A frame of the current epoch makes this the settled writer, as after a real attach.
        attachment.GetType().GetProperty("Frame", Members)!.SetValue(attachment,
            new TerminalFrame(0, 80, 24, 0, 0, true, false, false, [], []));
        attachment.GetType().GetField("frameEpoch", Members)!.SetValue(attachment, session.Epoch);
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Wait(Window window, Func<bool> done, string message)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            Flush(window);
            if (done()) return;
            Thread.Sleep(5);
        } while (timer.Elapsed < TimeSpan.FromSeconds(5));
        throw new InvalidOperationException(message);
    }

    private static void Capture(Window window, double scale, string view)
    {
        if (Environment.GetEnvironmentVariable("AL_ACCOUNT_EVIDENCE") is not { Length: > 0 } directory) return;
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)(window.ClientSize.Width * scale),
            (int)(window.ClientSize.Height * scale)), new Vector(scale * 96, scale * 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(Directory.CreateDirectory(directory).FullName, $"{view}-{scale * 100:0}.png"));
    }
}
