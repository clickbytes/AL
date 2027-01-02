using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

/// <summary>Exercise the Ctrl+period picker while a second window changes the available tools.</summary>
internal static class ContextSwitchChecks
{
    internal static void Run(TerminalWindow window, Action<DesktopFeatures> apply)
    {
        var original = window.settings.Current.Features;
        var terminal = window.Terminal;
        var previous = terminal.SearchFrame;
        var host = AlDialogHost.For(window);
        try
        {
            Reject("Task review", DesktopFeature.TaskReview);
            Reject("Add to task context", DesktopFeature.TaskReview);
            Reject("Compare output…", DesktopFeature.OutputComparison);
            Reject("Port Explorer", DesktopFeature.Ports);
            Reject("Inspect local port 4321", DesktopFeature.Ports);

            var adding = Pick("Add to task context");
            WaitUntil(() => ButtonFor("Context  1") is not null, "A fresh task context did not open.");
            Select("Send to…");
            WaitUntil(() => Choices() is not null, "The review handoff did not open.");
            Invalidate(DesktopFeature.TaskReview);
            SelectChoice("Scratchpad");
            Rejected(adding, "Task handoff");

            var reopened = Pick("Task review");
            WaitUntil(() => ButtonFor("Context  1") is not null, "Enabling Task review lost its local context.");
            var rows = Shown<ListBox>().Single(row => row.Name == "ReviewItems");
            rows.SelectedIndex = 1;
            VisualConsistencyChecks.Flush(window);
            Invalidate(DesktopFeature.TaskReview);
            Select("Remove");
            Wait(reopened);

            var final = Pick("Task review");
            WaitUntil(() => ButtonFor("Context  1") is not null, "An outdated review removed local context.");
            Select("Close");
            Wait(final);
            CheckDelayedProblems(changeTask: true);
            CheckDelayedProblems(changeTask: false);
            RecipeSwitchChecks.Run(window, apply);
        }
        finally
        {
            if (host.IsOpen) host.Cancel();
            if (window.settings.Current.Features != original) apply(original);
            terminal.Show(previous);
        }

        IEnumerable<T> Shown<T>() where T : Control => host.Surface?.GetVisualDescendants().OfType<T>() ?? [];
        Button? ButtonFor(string label) => Shown<Button>().SingleOrDefault(b => Equals(b.Content, label));
        ListBox? Choices() => Shown<ListBox>().SingleOrDefault(list => list.Name == "ToolChoices");

        void CheckDelayedProblems(bool changeTask)
        {
            var tasks = new ReviewTasks();
            var first = tasks.Current;
            tasks.Create("Other");
            tasks.Choose(first);
            var results = new TaskCompletionSource<ReviewItem[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var review = new TaskReviewDialog(window.Dialogs, tasks, () => results.Task,
                window.Options.Features.Capture(DesktopFeature.TaskReview));
            var shown = review.ShowAsync(ReviewPage.Problems, "");
            VisualConsistencyChecks.Flush(window);
            var collect = ButtonFor("Collect from screen") ?? throw new InvalidOperationException("No diagnostics control.");
            Select("Collect from screen");
            if (collect.IsEnabled) throw new InvalidOperationException("The read is not pending.");
            if (changeTask) Shown<ComboBox>().Single(box => box.Name == "ReviewTask").SelectedIndex = 1;
            else Invalidate(DesktopFeature.TaskReview);
            results.SetResult([new("Late problem", "Never display this result")]);
            WaitUntil(() => collect.IsEnabled, "Pending diagnostics did not settle.");
            if (tasks.All.Any(task => task.Problems.Count != 0))
                throw new InvalidOperationException("A stale read changed task diagnostics.");
            if (changeTask) Select("Close");
            Wait(shown);
        }

        void Invalidate(DesktopFeature feature)
        {
            apply(original.With(feature, false));
            apply(original);
        }

        void Select(string label)
        {
            var button = ButtonFor(label) ?? throw new InvalidOperationException($"Missing context control {label}.");
            if (!button.IsEnabled) throw new InvalidOperationException($"Inactive context control {label}.");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            VisualConsistencyChecks.Flush(window);
        }

        void SelectChoice(string label)
        {
            var choices = Choices() ?? throw new InvalidOperationException("The context picker is missing.");
            choices.SelectedItem = choices.ItemsSource!.OfType<ToolChoice>().Single(item => item.Title == label);
            Select("Select");
        }

        Task Pick(string label, DesktopFeature? invalidate = null)
        {
            terminal.Show(new TerminalFrame(1, 80, 8, 0, 0, true, false, false, [new(0, 0, "localhost:4321", 0, 0)], []));
            terminal.SelectLoadedText();
            var pending = window.FileTools.ShowContextAsync(terminal);
            VisualConsistencyChecks.Flush(window);
            if (invalidate is { } feature) Invalidate(feature);
            SelectChoice(label);
            return pending;
        }

        void Reject(string label, DesktopFeature feature) => Rejected(Pick(label, feature), label);

        void Rejected(Task request, string label)
        {
            WaitUntil(() => request.IsCompleted || host.IsOpen, $"No result from {label}.");
            if (host.IsOpen || window.Notices.History.FirstOrDefault()?.Text != CommandAvailability.Outdated)
                throw new InvalidOperationException($"An outdated {label} was not rejected.");
            Wait(request);
        }
    }
}
