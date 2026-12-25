using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class PaneWorkspaceProbe
{
    private static async Task CheckFullSessionAsync(TerminalWindow window, SessionClient client, string path,
        SessionInfo editor, SessionInfo build, CancellationToken token)
    {
        var controller = window.Controller;
        // The window can change between opening the palette and choosing. AL says so then, and a person tries again.
        async Task Command(string query, TerminalWindow? source = null)
        {
            var owner = source ?? window;
            Notice? Refusal() => owner.Notices.History.FirstOrDefault(notice => notice.Text == CommandAvailability.Outdated);
            for (var attempt = 1; ; attempt++)
            {
                var before = Refusal();
                await ChooseAsync(query, owner);
                if (ReferenceEquals(Refusal(), before)) return;
                Require(attempt < 3, $"P3 the window keeps changing before {query}");
            }
        }

        async Task ChooseAsync(string query, TerminalWindow owner)
        {
            var palette = owner.GetVisualDescendants().OfType<CommandPalette>().Single();
            Click(owner.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "OpenCommandPalette"));
            Require(palette.IsVisible, $"P3 open palette for {query}");
            var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
            search.Text = query;
            var results = palette.GetVisualDescendants().OfType<ListBox>().Single();
            var selectedIndex = -1;
            await WaitAsync(() =>
            {
                var exact = results.Items.OfType<ListBoxItem>().Where(row =>
                    row.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                        label.Name == "PaletteResultTitle" && string.Equals(
                            label.Text?.Replace(" · ", " ", StringComparison.Ordinal), query, StringComparison.OrdinalIgnoreCase)))
                    .ToArray();
                if (exact.Length == 1) selectedIndex = results.Items.IndexOf(exact[0]);
                else if (results.Items.Count == 1) selectedIndex = 0;
                return selectedIndex >= 0;
            }, $"P3 unique command {query}", token, () => $"found {results.Items.Count}");
            results.SelectedIndex = selectedIndex;
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            await WaitAsync(() => !palette.IsVisible && !((IWorkspaceWindow)owner).IsChangingLayout &&
                !owner.Controller.Busy, $"P3 command {query}", token);
        }

        await Command("Split down");
        await WaitAsync(() => Panes(window).Count == 2 && Panes(window).Any(p =>
            p.Controller.Current is { } current && current.Id != build.Id && p.Controller.CanWrite),
            "P3 third terminal", token, () => controller.Message);
        var logs = Panes(window).Single(p => p.Controller.Current?.Id != build.Id).Controller.Current!;
        await Command("New screen");
        await WaitAsync(() => controller.Current is { } current && current.Id != editor.Id &&
            controller.CanWrite && controller.Sessions.Count == 4, "P3 second screen ready", token, () => controller.Message);
        var runner = controller.Current!;
        await Command("Show screen to the right Screen 1");
        await WaitAsync(() => Panes(window).Count == 3 && Panes(window).Any(p => p.Controller.Current?.Id == editor.Id),
            "P3 screen pair", token, () => controller.Message);
        await Command($"Show read-only copy below {logs.ProcessId}");
        await WaitAsync(() => Panes(window).Count == 4 &&
            Panes(window).Count(p => p.Controller.Current?.Id == logs.Id) == 2, "P3 shared logs", token);
        window.Terminal.Focus();
        await WaitAsync(() => window.Terminal.IsFocused, "P3 runner active", token);
        window.UpdateLayout();

        WorkspaceWindowSnapshot Capture() => window.CaptureMainWindow() ??
            throw new InvalidOperationException("P3 workspace lost");
        var layout = Capture();
        Require(window.GetVisualDescendants().OfType<Border>().Single(row => row.Name == "ScreenRow").IsEffectivelyVisible,
            "P3 second screen expands the screen row");
        Require(layout.Tabs.Length == 2 && layout.Tabs[0].Root is WorkspaceSplitSnapshot &&
            layout.ScreenLayout is WorkspaceScreenSplit { FirstPercent: 60, Axis: WorkspaceSplitAxis.Horizontal } &&
            layout.ActiveTabId == layout.Tabs[1].Id, "P3 two independent split levels and active runner");
        var bindings = layout.Tabs.SelectMany(tab => tab.Root.EnumeratePanes())
            .Select(pane => pane.Session).ToArray();
        Require(bindings.Length == 5 && bindings.Distinct().Count() == 4 &&
            bindings.Count(link => link?.SessionId == logs.Id) == 2 && bindings.All(link =>
                link?.OwnerGeneration == controller.Generation), "P3 five panes, four live bindings");
        await WaitAsync(() => Panes(window).All(pane => pane.Terminal.SearchFrame is not null),
            "P3 visible panes have terminal frames", token);
        PreviewProbe.Capture(window, Path.ChangeExtension(path, "full-session.png"));
        var screenRow = window.GetVisualDescendants().OfType<Border>().Single(row => row.Name == "ScreenRow");
        var sessionTab = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == $"FullSessionTab_{window.Workspace.Id:N}");
        await Command("Hide session tabs");
        Require(screenRow.IsEffectivelyVisible && !sessionTab.IsEffectivelyVisible, "P3 hide session tabs keeps the screen row");
        await Command("Show session tabs");
        Require(screenRow.IsEffectivelyVisible && sessionTab.IsEffectivelyVisible, "P3 restore session tabs");
        var options = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "NewTabOptions");
        Click(options);
        await WaitAsync(() => Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(options) is MenuFlyout { IsOpen: true },
            "P3 screen menu", token);
        var menu = (MenuFlyout)Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(options)!;
        var maximize = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Maximize screen"));
        Require(maximize.IsEffectivelyEnabled, "P3 maximize menu enabled");
        maximize.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        menu.Hide();
        await WaitAsync(() => Panes(window).Count == 1, "P3 maximized screen", token);
        Require(Capture().ScreenLayout == layout.ScreenLayout, "P3 maximize preserves split ratio");
        await Command("Restore screen split");
        await WaitAsync(() => Panes(window).Count == 4, "P3 restored split", token);
        var buildPane = Panes(window).Single(p => p.Controller.Current?.Id == build.Id);
        Button OverviewButton(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
        Click(OverviewButton("ToggleSessionOverview"));
        window.UpdateLayout();
        var tree = window.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Name == "OverviewScreens");
        Button ExpandFirst() => tree.GetVisualDescendants().OfType<Button>().Single(b =>
            Avalonia.Automation.AutomationProperties.GetName(b) == "Expand Screen 1");
        Require(tree.IsEffectivelyVisible && tree.GetVisualDescendants().OfType<Button>()
            .Count(b => b.Name?.StartsWith("OverviewPane_") == true) == 2, "P3 only current screen initially expanded");
        Click(ExpandFirst());
        window.UpdateLayout();
        Require(tree.GetVisualDescendants().OfType<Button>().Count(b => b.Name?.StartsWith("OverviewPane_") == true) == 5,
            "P3 two screens and five nested panes");
        async Task Rename(Button button, string name)
        {
            button.Focus();
            button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F2 });
            await WaitAsync(() => AlDialogHost.For(window).IsOpen, "P3 F2 rename", token);
            var dialog = AlDialogHost.For(window).Surface!;
            var input = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "WorkspaceSnapshotName");
            input.Text = name;
            var accept = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SaveWorkspaceSnapshot");
            await WaitAsync(() => accept.IsEffectivelyEnabled, "P3 valid display name", token);
            Click(accept);
            await WaitAsync(() => tree.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == name),
                "P3 Explorer reflects rename", token);
        }
        await Rename(tree.GetVisualDescendants().OfType<Button>().Single(b =>
            b.Name?.StartsWith("OverviewScreen_") == true && b.GetVisualDescendants().OfType<TextBlock>()
                .Any(label => label.Text == "Screen 2")), "Backend");
        await Rename(OverviewButton($"OverviewPane_{layout.Tabs[1].ActivePaneId:N}"), "Runner");
        window.UpdateLayout();
        PreviewProbe.Capture(window, Path.ChangeExtension(path, "overview.png"));
        var buildId = layout.Tabs[0].Root.EnumeratePanes()
            .Single(p => p.Session?.SessionId == build.Id).Id;
        Click(OverviewButton($"OverviewPane_{buildId:N}"));
        await WaitAsync(() => buildPane.Terminal.IsFocused && Capture().ActiveTabId == layout.Tabs[0].Id,
            "P3 sidebar cross-screen focus", token);
        if (tree.IsEffectivelyVisible) Click(OverviewButton("ToggleSessionOverview"));
        await SendShellMarkerAsync(buildPane.Terminal, buildPane.Controller, "P3-BUILD", token);
        window.Terminal.Focus();
        await SendShellMarkerAsync(window.Terminal, controller, "P3-RUNNER", token);
        Require(!ContainsLine(controller.Frame, "P3-BUILD") && !ContainsLine(buildPane.Controller.Frame, "P3-RUNNER"),
            "P3 cross-screen input is isolated");
        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var before = lifetime.Windows.ToHashSet();
        var original = Capture();
        try
        {
            await Command("Move screen to new window");
            await WaitAsync(() => lifetime.Windows.OfType<TerminalWindow>().Any(candidate =>
                !before.Contains(candidate) && candidate.CaptureMainWindow()?.Tabs.Length == 1) &&
                Capture().Tabs.Length == 1, "P3 screen detaches into separate window", token, () => controller.Message);
            var target = lifetime.Windows.OfType<TerminalWindow>().Single(candidate => !before.Contains(candidate));
            var moved = target.CaptureMainWindow()!;
            foreach (var owner in new[] { window, target })
                Require(owner.GetVisualDescendants().OfType<StackPanel>().Single(row => row.Name == "SessionTabStrip").Children.Count == 1 &&
                    owner.GetVisualDescendants().OfType<Button>().Count(b => b.Name == $"FullSessionTab_{window.Workspace.Id:N}") == 1,
                    "P3 split windows show one screen tab each and share one session tab");
            Require(target.Workspace.Id == window.Workspace.Id && moved.ActiveTabId == original.ActiveTabId &&
                moved.Tabs.Single().ActivePaneId == original.Tabs[1].ActivePaneId, "P3 screen and pane identity after move");
            await Command("Move screen to other window", target);
            await WaitAsync(() => !lifetime.Windows.Contains(target) && Capture().Tabs.Length == 2,
                "P3 screen returns to original window", token, () => target.Controller.Message);
            var returned = Capture();
            Require(returned.ActiveTabId == original.ActiveTabId && returned.ScreenLayout == original.ScreenLayout &&
                returned.Tabs.Single(item => item.Id == returned.ActiveTabId).ActivePaneId == original.Tabs[1].ActivePaneId,
                "P3 return keeps outer proportions and focus");
            window.UpdateLayout();
            PreviewProbe.Capture(window, Path.ChangeExtension(path, "returned.png"));
        }
        finally
        {
            foreach (var target in lifetime.Windows.OfType<TerminalWindow>().Where(candidate => !before.Contains(candidate)).ToArray())
                await target.CloseForRestoreRollbackAsync();
        }
        var live = await client.ListAsync(token);
        Require(live.Length == 4 && new[] { editor, build, logs, runner }.All(expected =>
            live.Any(item => SameProcess(item, expected))), "P3 no additional shell");

        var finalLayout = Capture();
        Require(finalLayout.Tabs.Any(t => t.DisplayName == "Backend" &&
            t.Root.EnumeratePanes().Any(p => p.DisplayName == "Runner")),
            "P3 move preserves screen and terminal names");
        var saved = await window.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, "Interactive P3");
        Require(saved.Id is not null, saved.Message);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await closed.Task.WaitAsync(token);
        var launcher = new TerminalWindow(diagnostic: true) { ShowInTaskbar = false };
        try
        {
            launcher.Show();
            await launcher.Controller.StartAsync();
            var message = await launcher.OpenCatalogEntryAsync(window.Workspace.Id);
            var resumed = lifetime.Windows.OfType<TerminalWindow>().SingleOrDefault(w => w.Workspace.Id == window.Workspace.Id)
                ?? throw new InvalidOperationException($"P3 catalog resume failed: {message}");
            await WaitAsync(() =>
            {
                var views = Panes(resumed);
                return views.Count == 5 && views.All(view => view.IsEffectivelyVisible &&
                    view.Controller.Generation == client.Generation && view.Controller.Current is { } current &&
                    live.Any(expected => SameProcess(current, expected))) &&
                    views.GroupBy(view => view.Controller.Current!.Id).Count() == 4 &&
                    views.GroupBy(view => view.Controller.Current!.Id).All(group => group.Count(view => view.Controller.CanWrite) == 1) &&
                    views.Any(view => view.Terminal.IsFocused && view.Terminal.CanWrite && view.Controller.Current?.Id == runner.Id);
            }, "P3 resumed four writers and one duplicate observer with focused runner", token);
            Require(resumed.Workspace.DisplayName == window.Workspace.DisplayName,
                "P3 catalog resume preserves the automatic session title");
            var actual = resumed.CaptureMainWindow()!;
            Require(actual.Id == finalLayout.Id && actual.ActiveTabId == finalLayout.ActiveTabId &&
                actual.ScreenLayout == finalLayout.ScreenLayout && actual.Tabs.SequenceEqual(finalLayout.Tabs),
                "P3 catalog roundtrip keeps screen and pane identity, ratios, profiles and order");
            var afterResume = await client.ListAsync(token);
            Require(afterResume.Length == 4 && live.All(expected => afterResume.Any(item => SameProcess(item, expected))),
                "P3 interactive Resume reuses all four processes");
            await WaitAsync(() => Panes(resumed).Count == 5 && Panes(resumed).All(pane => pane.Terminal.SearchFrame is not null),
                "P3 resumed panes have terminal frames", token);
            // Narrow headers show no readings, so this asks whether each pane received one, not where it is drawn.
            await WaitAsync(() => Panes(resumed).All(pane => pane.Footer.GetLogicalDescendants().OfType<TextBlock>()
                .Any(label => label.Name == "PaneCpu" && label.Text?.Contains('%') == true)),
                "All panes receive job CPU readings", token);
            resumed.UpdateLayout();
            PreviewProbe.Capture(resumed, Path.ChangeExtension(path, "resumed.png"));
            await File.WriteAllLinesAsync(Path.ChangeExtension(path, "bindings.txt"),
                actual.Tabs.SelectMany(tab => tab.Root.EnumeratePanes()
                    .Select(pane => $"workspace={window.Workspace.Id} screen={tab.Id} pane={pane.Id} " +
                        $"generation={pane.Session!.OwnerGeneration} terminal={pane.Session.SessionId} " +
                        $"pid={live.Single(session => session.Id == pane.Session.SessionId).ProcessId} observer={!Panes(resumed).Single(view => view.PaneId == pane.Id).Controller.CanWrite}")), token);
        }
        finally
        {
            foreach (var target in lifetime.Windows.OfType<TerminalWindow>().Where(candidate => !before.Contains(candidate)).ToArray())
                await target.CloseForRestoreRollbackAsync();
        }
    }
}
