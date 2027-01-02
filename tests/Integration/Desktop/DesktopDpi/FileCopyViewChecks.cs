using System.Diagnostics;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

// A move whose rename waits keeps a copy running for as long as a check needs it.
internal static class FileCopyViewChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-copy-ui-").FullName;
        var window = new TerminalWindow(diagnostic: true) { Width = 1040, Height = 680 };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        using var gate = new ManualResetEventSlim();
        try
        {
            var source = LocalFiles.CreateFolder(root, "source");
            var target = LocalFiles.CreateFolder(root, "target");
            var file = Path.Combine(source, "waiting.bin");
            File.WriteAllBytes(file, new byte[200_000]);
            window.Show();
            var files = window.Browser.View;
            var status = window.GetVisualDescendants().OfType<BusyIndicator>()
                .Single(b => b.Name == "WorkspaceActivity");

            var copy = Start(status);
            var cancel = Button("CancelCopy");
            var row = (Panel)status.Parent!;
            Check(cancel.IsEffectivelyVisible && cancel.Bounds.Width > 0 &&
                row.Children.IndexOf(cancel) == row.Children.IndexOf(status) + 1,
                "Cancel stands beside the progress in the status bar");
            Press(cancel);
            gate.Set();
            Wait(() => copy.IsCompleted, "cancel");
            Check(copy.Result.StartsWith("Cancelled. Moved 0 of 1", StringComparison.Ordinal) && File.Exists(file) &&
                Directory.GetFiles(target).Length == 0 && !Buttons("CancelCopy").Any(),
                "a cancelled move leaves the source, an empty target and no button");

            const RawInputModifiers shortcut = RawInputModifiers.Control | RawInputModifiers.Shift;
            window.KeyPress(Key.M, shortcut, PhysicalKey.M, "");
            window.KeyRelease(Key.M, shortcut, PhysicalKey.M, "");
            Wait(() => window.ShowingFiles && !files.Busy, "open Files");
            copy = Start(files.Activity);
            cancel = Button("CancelCopy");
            Check(cancel.IsEffectivelyVisible && cancel.Bounds.Width > 0 && cancel.Bounds.Height > 0 &&
                ReferenceEquals(cancel.Parent, files.Activity.Parent) &&
                cancel.Bounds.Left >= files.Activity.Bounds.Right - 1 && files.Activity.Bounds.Width > 0,
                "Cancel stands beside the progress in Files");
            Press(cancel);
            gate.Set();
            Wait(() => copy.IsCompleted, "cancel in Files");
            Check(copy.Result.StartsWith("Cancelled.", StringComparison.Ordinal) && !Buttons("CancelCopy").Any(),
                "Cancel in Files ends the copy");

            copy = Start(files.Activity);
            var second = files.Copies.RunAsync(new FileTransfer([file], target, Move: false), files.Activity, "Queued copy");
            Check(files.Copies.Waiting == 1 && !second.IsCompleted, "second transfer waits its turn");
            window.Browser.Enabled = false;
            gate.Set();
            Wait(() => copy.IsCompleted && second.IsCompleted, "disable Files during copy");
            Check(second.Result.StartsWith("Cancelled.", StringComparison.Ordinal), "disabling also cancels the queued copy");
            Check(copy.Result.StartsWith("Cancelled. Moved 0 of 1", StringComparison.Ordinal) &&
                !files.Copies.Running && !Buttons("CancelCopy").Any() && File.Exists(file) &&
                Directory.GetFiles(target).Length == 0, "disabling Files cancels the hidden transfer");
            window.Browser.Enabled = true;

            var dialog = AlDialogHost.For(window);
            copy = Start(status);
            window.Close();
            Wait(() => dialog.IsOpen, "close question");
            Check(dialog.Title == "Files are being copied" && !closed, "closing during a copy asks");
            Press(DialogButton("Wait"));
            Wait(() => !dialog.IsOpen, "wait");
            Check(!closed && window.IsVisible && !copy.IsCompleted, "Wait keeps the window and the copy");
            window.Close();
            Wait(() => dialog.IsOpen, "second close question");
            Press(DialogButton("Cancel copy and close"));
            Check(!closed, "the window waits for the copy to end");
            gate.Set();
            Wait(() => closed && copy.IsCompleted, "cancel and close");
            Check(File.Exists(file) && Directory.GetFiles(target).Length == 0, "closing leaves no partial target");
            Directory.Delete(root, true);
            Console.WriteLine("PASS copy Cancel in Files and the status bar, " +
                "and the question before a close during a copy");

            Task<string> Start(BusyIndicator indicator)
            {
                gate.Reset();
                var transfer = new FileTransfer([file], target, Move: true)
                {
                    Rename = (_, _) =>
                    {
                        gate.Wait();
                        return false;
                    }
                };
                var running = files.Copies.RunAsync(transfer, indicator, "Moving files…");
                VisualConsistencyChecks.Flush(window);
                return running;
            }
        }
        catch
        {
            Console.Error.WriteLine("File copy view check data kept in " + root);
            throw;
        }
        finally
        {
            gate.Set();
            if (!closed) window.Close();
        }

        IEnumerable<Button> Buttons(string name) =>
            window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == name);
        Button Button(string name) => Buttons(name).Single();
        Button DialogButton(string text) => AlDialogHost.For(window).GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, text));

        void Press(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            VisualConsistencyChecks.Flush(window);
        }

        void Wait(Func<bool> done, string operation)
        {
            var elapsed = Stopwatch.StartNew();
            while (!done())
            {
                Check(elapsed.Elapsed < CheckLimits.Hang, "timeout during " + operation);
                VisualConsistencyChecks.Flush(window);
                Thread.Sleep(5);
            }
        }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("File copy view check failed for " + label);
    }
}
