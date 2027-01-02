using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

internal static class TaskHandoffChecks
{
    internal static void Run(TerminalWindow owner, Action invalidate)
    {
        var window = new TerminalWindow(diagnostic: true, workspace: WorkspaceContext.Create(), services: owner.Services)
            { Width = 1080, Height = 670 };
        var host = AlDialogHost.For(window);
        try
        {
            window.Show();
            window.Activate();
            WaitUntil(() => !window.BlocksTerminalInput, "Task handoff window did not open.");
            Exercise(window, host, invalidate);
        }
        finally
        {
            if (host.IsOpen) host.Cancel();
            Wait(window.CloseForRestoreRollbackAsync());
            owner.Activate();
            VisualConsistencyChecks.Flush(owner);
        }
    }

    private static void Exercise(TerminalWindow window, AlDialogHost host, Action invalidate)
    {
        var destination = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
        var source = destination with { Id = Guid.NewGuid(), ProcessId = 12001 };
        var lines = Enumerable.Range(1, 12).Select(i => $"Line {i}: verify the selected task context before inserting it.").ToArray();
        var content = new TerminalFrame(1, 80, lines.Length, 0, 0, true, false, false,
            lines.Select((line, i) => new TerminalRun(i, 0, line, 0, 0)).ToArray(), []);
        var other = new TerminalFrame(2, 80, 8, 0, 0, true, false, false, [new(0, 0, "Not approved", 0, 0)], []);
        var receiving = ConnectedFixture.ShowScreen(window, destination, frame: other);
        var sending = ConnectedFixture.ShowScreen(window, source, frame: content);
        receiving.Terminal.CanWrite = sending.Terminal.CanWrite = true;
        var writes = new List<(Guid Id, long Epoch, string Part)>();
        receiving.Terminal.PasteWrite = sending.Terminal.PasteWrite = (_, target, part) =>
        {
            writes.Add((target.Id, target.Epoch, part));
            return Task.FromResult(true);
        };
        sending.Terminal.Focus();
        Flush();
        sending.Terminal.Show(other);
        sending.Terminal.SelectLoadedText();
        var stale = Command("tools.review.add");
        Require(stale.Current(), "Add to task context is unavailable before the switch.");
        invalidate();
        Require(!stale.Current(), "Re-enabling Task review revived a stale Add command.");
        var ignored = stale.Execute();
        WaitUntil(() => ignored.IsCompleted || host.IsOpen, "Stale task command did not return.");
        Require(!host.IsOpen, "A stale Add command opened a review.");
        Wait(ignored);

        sending.Terminal.Show(content);
        sending.Terminal.SelectLoadedText();
        var expected = "Task · Current task  [Terminal text] " + string.Join(" ", lines);
        var adding = OpenApproval("tools.review.add");
        Click("Cancel");
        Wait(adding);
        Require(writes.Count == 0, "Cancelling the destination review wrote input.");

        var hidden = OpenApproval("tools.review");
        invalidate();
        Click("Insert");
        Wait(hidden);
        Require(writes.Count == 0, "A revoked task was inserted after re-enabling Task review.");

        var changed = OpenApproval("tools.review");
        ConnectedFixture.SetCurrent(receiving.Controller, destination with { Epoch = destination.Epoch + 1 }, other);
        Click("Insert");
        Wait(changed);
        Require(writes.Count == 0, "Another writer received an earlier approval.");
        ConnectedFixture.SetCurrent(receiving.Controller, destination, other);

        var valid = OpenApproval("tools.review");
        Click("Insert");
        Wait(valid);
        Require(writes.SequenceEqual([(destination.Id, destination.Epoch, expected)]),
            "Only the complete reviewed single line should reach the selected writer once, without Enter.");

        WorkspaceCommand Command(string id) => window.CatalogUi.Registry.Find(window.InputUi.CommandContextNow(), id)
            ?? throw new InvalidOperationException($"Missing task command {id}.");
        void Flush() => VisualConsistencyChecks.Flush(window);
        IEnumerable<T> Shown<T>() where T : Control => host.Surface?.GetVisualDescendants().OfType<T>() ?? [];
        Button? ButtonFor(string label) => Shown<Button>().SingleOrDefault(b => Equals(b.Content, label));

        void Click(string label)
        {
            var button = ButtonFor(label) ?? throw new InvalidOperationException($"Missing task control {label}.");
            Require(button.IsEnabled, $"Inactive task control {label}.");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }

        Task OpenApproval(string id)
        {
            var request = Command(id).Execute();
            WaitUntil(() => ButtonFor("Send to…") is not null || request.IsCompleted, "Task context did not open.");
            Require(Shown<SelectableTextBlock>().SingleOrDefault(t => t.Name == "ReviewPreview")?.Text == expected,
                "The task preview changed the selected text or included a stale selection.");
            Click("Send to…");
            ListBox? Picker() => Shown<ListBox>().SingleOrDefault(list => list.Name == "ToolChoices");
            WaitUntil(() => Picker() is not null, "Task destinations did not appear.");
            var list = Picker()!;
            list.SelectedItem = list.ItemsSource!.OfType<ToolChoice>().Single(choice =>
                choice.Title.EndsWith($"PID {destination.ProcessId}", StringComparison.Ordinal));
            Click("Select");
            WaitUntil(() => ButtonFor("Insert") is not null || request.IsCompleted, "No insertion review.");
            Require(ButtonFor("Insert") is not null && window.Terminal == receiving.Terminal &&
                host.Title?.Contains($"PID {destination.ProcessId}") == true && writes.Count == 0,
                $"Expected approval for the selected writer. Last notice: {window.Notices.History.FirstOrDefault()?.Text}");
            var approved = Shown<TextBox>().Single(box => box.IsReadOnly).Text;
            Require(approved?.ReplaceLineEndings("\n").EndsWith("\n\n" + expected, StringComparison.Ordinal) == true,
                "Destination review must show the entire task, including text after 600 characters.");
            return request;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
