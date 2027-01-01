using AL.Desktop;
using AL.Workspaces;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class ToolFeedbackChecks
{
    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            CheckConnections();
            CheckLimits();
            CheckExtension();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Console.WriteLine("PASS connection action targets, pending limit reads, retry and interrupted extension requests");
    }

    private static void CheckConnections()
    {
        var launch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var profile = new ConnectionProfile(Guid.NewGuid(), "Build", ConnectionProtocol.Ssh, "build");
        var count = 0;
        var view = new ConnectionCatalogView(TerminalTheme.Carbon, () => { }, (opening, direction, _, _) =>
        {
            Check(opening == profile && direction == WorkspaceAxis.Horizontal, "SSH target changed");
            count++;
            return launch.Task;
        });
        view.SetProfiles([profile], null);
        var window = new Window { Width = 900, Height = 450, Content = view };
        try
        {
            window.Show();
            VisualConsistencyChecks.Flush(window);
            Button Action(string caption) => view.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Content as string == caption);
            var split = Action("Split right");
            split.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            split.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            VisualConsistencyChecks.Flush(window);
            Check(count == 1 && !Action("Connect").IsEnabled && !Action("Split down").IsEnabled &&
                AutomationProperties.GetName(Action("Starting SSH…"))!.Contains(profile.Name), "pending split");
            launch.SetResult();
            SubstituteSessionHost.WaitUntil(() =>
            {
                VisualConsistencyChecks.Flush(window);
                return view.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Split right" && b.IsEnabled);
            }, "SSH launch cleared after completion");
        }
        finally { window.Close(); }
    }

    private static void CheckLimits()
    {
        var view = new ResourceDisplay("Test", Brushes.White, Brushes.White, Brushes.White, Brushes.White);
        var window = new Window { Width = 500, Height = 480, Content = view };
        try
        {
            window.Show();
            var target = new ResourceTarget(Guid.NewGuid(), null, Guid.NewGuid(), 1, false, null, 0);
            var state = new ResourceViewState(target, null, "Shell", null, null, null, true);
            view.Update(state);
            using (var delay = new CancellationTokenSource(400)) Dispatcher.UIThread.MainLoop(delay.Token);
            VisualConsistencyChecks.Flush(window);
            bool Reading() => view.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => t.IsEffectivelyVisible && t.Text == "Reading limits from host…");
            Check(Reading(), "slow limit read not shown");
            view.Update(state with { Busy = false, Message = "Timed out", Failure = PresentationPhase.Cancelled });
            Check(!Reading() && view.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Name == "TestReload").IsEffectivelyVisible, "timeout must offer a new read");
        }
        finally { window.Close(); }
    }

    private static void CheckExtension()
    {
        var host = new ExtensionHostService();
        try
        {
            var presenter = new ExtensionPresenter(host);
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = presenter.PerformAsync(_ => pending.Task, CancellationToken.None, () => { }, true);
            Check(presenter.Busy, "missing extension pending state");
            pending.SetCanceled();
            SubstituteSessionHost.WaitUntil(() => request.IsCompleted, "extension interruption");
            Check(request.GetAwaiter().GetResult()?.Contains("interrupted") == true &&
                presenter.Phase == PresentationPhase.Cancelled, "unrelated cancellation reported as a timeout");
            using var lifetime = new CancellationTokenSource();
            var result = presenter.PerformAsync(_ =>
            {
                lifetime.Cancel();
                return Task.CompletedTask;
            }, lifetime.Token, () => { }, false);
            Check(result.GetAwaiter().GetResult() is null && presenter.Phase == PresentationPhase.Cancelled,
                "late completion must stay silent after closing");
        }
        finally { host.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
