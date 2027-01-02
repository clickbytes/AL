using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

/// <summary>Exercise the output commands with a real screen, two attached panes and a delayed history page.</summary>
internal static class CompareViewChecks
{
    internal static void Run(TerminalWindow owner, Action<DesktopFeatures> apply) =>
        PaneHost.InUiContext(() => Exercise(owner, apply));

    private static void Exercise(TerminalWindow owner, Action<DesktopFeatures> apply)
    {
        using var shared = new PaneHost();
        var primary = shared.Terminals.Add(true);
        var other = shared.Terminals.Add(true);
        var answer = shared.Host.Answers!;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var historyReads = 0;
        var replace = false;
        const string diagnostic = @"C:\work\App.cs(7,3): error CS0103: Missing name";
        shared.Host.Answers = async (request, reply) =>
        {
            if (request.Op == "terminal.prompts") return reply with { Prompts = new(0, 5, [0, 2, 4], null, false) };
            if (request.Op == TerminalHistoryPage.Operation)
            {
                if (Interlocked.Increment(ref historyReads) == 2)
                {
                    entered.SetResult();
                    await release.Task;
                }
                return reply with { History = new(0, 5, 0, ["prompt A", "before", "prompt B", "after", "prompt C"], false) };
            }
            var result = await answer(request, reply);
            if (result is not { Frame: { } frame, Info: { } session }) return result;
            var first = session.Id == primary.Id;
            return result with
            {
                Info = first && Volatile.Read(ref replace) ? session with { ProcessId = session.ProcessId + 100 } : session,
                Frame = frame with { Runs = [new(0, 0, first ? diagnostic : "split output", 0, 0)] }
            };
        };

        var window = new TerminalWindow(true, WorkspaceContext.Create(), services: owner.Services)
        {
            Width = 1000, Height = 620, PaneConnecting = controller => shared.Host.Serve(controller)
        };
        var dialog = AlDialogHost.For(window);
        var original = owner.settings.Current.Features;
        try
        {
            shared.Host.Serve(window.Controller);
            window.Show();
            window.Activate();
            Wait(window.Controller.StartAsync());
            ConnectedFixture.Select(window, other.Id);
            var alternate = window.PaneUi.displayedTab;
            var first = ConnectedFixture.Select(window, primary.Id);
            var screen = window.PaneUi.displayedTab;
            Require(alternate.HasValue && screen.HasValue && alternate != screen, "The fixture needs two screens.");

            apply(original.With(DesktopFeature.OutputComparison, false));
            var watch = Command("tools.watch");
            WaitUntil(() => Find<ComboBox>("WatchCondition") is not null, "Compare disabled Watch.");
            Escape(watch);
            var diagnostics = Command("tools.diagnostics");
            WaitUntil(() => Find<ListBox>("OutputChoices") is not null, "Compare disabled compiler diagnostics.");
            Escape(diagnostics);
            apply(original);

            var completed = Command("tools.diff");
            Difference(completed, "before", "after");
            var pending = Command("tools.diff");
            Wait(entered.Task);
            Wait(window.ScreenUi.SelectViewAsync(alternate));
            Require(window.ActiveController.Current?.Id == other.Id, "The active screen did not change.");
            release.SetResult();
            Rejected(pending);
            Wait(window.ScreenUi.SelectViewAsync(screen));

            Wait(window.PaneUi.SplitWorkspaceAsync(WorkspaceAxis.Horizontal));
            WaitUntil(() => window.ActiveController != first && window.ActiveController.Frame is not null,
                "The second pane did not start.");
            var panes = ComparePanes();
            Accept();
            Difference(panes, "split output", diagnostic);

            var stale = ComparePanes();
            Volatile.Write(ref replace, true);
            WaitUntil(() => first.Current?.ProcessId == primary.ProcessId + 100, "The process in the selected pane did not change.");
            Accept();
            Rejected(stale);
        }
        finally
        {
            release.TrySetResult();
            if (dialog.IsOpen) dialog.Cancel();
            if (owner.settings.Current.Features != original) apply(original);
            Wait(window.CloseForRestoreRollbackAsync());
            owner.Activate();
        }

        T? Find<T>(string name) where T : Control =>
            dialog.Surface?.GetVisualDescendants().OfType<T>().SingleOrDefault(item => item.Name == name);

        Task Command(string id)
        {
            window.PaneUi.ActiveTerminal.Focus();
            VisualConsistencyChecks.Flush(window);
            var command = window.CatalogUi.Registry.Find(window.InputUi.CommandContextNow(), id)
                ?? throw new InvalidOperationException($"Missing command {id}.");
            return command.Execute();
        }

        Task ComparePanes()
        {
            var task = Command("tools.diff");
            WaitUntil(() => Find<ListBox>("OutputChoices") is not null, "The pane picker did not open.");
            var choices = Find<ListBox>("OutputChoices")!;
            Require(choices.ItemCount == 2, "The picker included a pane from a different screen.");
            choices.SelectedIndex = 1;
            return task;
        }

        void Accept() => dialog.Surface!.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Compare"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        void Difference(Task task, string removed, string added)
        {
            WaitUntil(() => Find<SelectableTextBlock>("OutputDifference") is not null, "The comparison did not open.");
            var text = Find<SelectableTextBlock>("OutputDifference")!.Text ?? "";
            Require(text.Contains("- " + removed) && text.Contains("+ " + added) && !text.Contains("prompt "),
                $"Wrong comparison result {text}");
            Escape(task);
        }

        void Escape(Task task)
        {
            var terminal = window.PaneUi.ActiveTerminal;
            VisualConsistencyChecks.Flush(window);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            Wait(task);
            WaitUntil(() => !dialog.IsOpen && terminal.IsFocused, "Escape did not restore focus to the source terminal.");
        }

        void Rejected(Task task)
        {
            WaitUntil(() => task.IsCompleted || dialog.IsOpen, "The stale comparison never settled.");
            Require(!dialog.IsOpen && window.Notices.History.FirstOrDefault()?.Text == CommandAvailability.Outdated,
                "A comparison of a stale terminal was not rejected.");
            Wait(task);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
