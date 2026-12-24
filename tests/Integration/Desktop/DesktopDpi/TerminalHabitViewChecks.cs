using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AL.Session.Contracts;
using Fixture = AL.Desktop.TerminalMouseViewChecks.Fixture;

namespace AL.Desktop;

/// <summary>Words and rows by clicks, and the pane that a drop lands in.</summary>
internal static class TerminalHabitViewChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] Rows = [@"see C:\src\a.cs:12 (now)", "界ab漢 and more"];

    internal static void Run()
    {
        CheckClicks();
        CheckProgramMouse();
        CheckDropOnPanes();
        Console.WriteLine("PASS double and triple click, drag by words and rows, and drop on the pane under the pointer");
    }

    private static void CheckClicks()
    {
        using var it = new Fixture();
        var view = it.View;
        it.Show(TerminalMouse.None, rows: Rows);

        Clicks(it, 7, 0, 1);
        Check(!view.HasSelection, "one click selects nothing");
        Clicks(it, 7, 0, 2);
        Check(Selected(view) == @"C:\src\a.cs:12", "double click selects a path, received " + Selected(view));
        Clicks(it, 1, 1, 2);
        Check(Selected(view) == "界ab漢", "a wide character is whole, received " + Selected(view));
        Clicks(it, 19, 0, 2);
        Check(Selected(view) == "(", "a word of one character stays selected");
        Clicks(it, 30, 0, 2);
        Check(!view.HasSelection, "a double click on blank cells selects nothing");
        Clicks(it, 7, 0, 3);
        Check(Selected(view) == Rows[0], "triple click selects the row, received " + Selected(view));
        Clicks(it, 7, 0, 1);
        Check(!view.HasSelection, "a later click clears the selection");

        DragAfter(it, 2, Fixture.At(1, 0), Fixture.At(7, 0));
        Check(Selected(view) == @"see C:\src\a.cs:12", "drag after a double click extends by words, received " + Selected(view));
        DragAfter(it, 2, Fixture.At(7, 0), Fixture.At(1, 0));
        Check(Selected(view) == @"see C:\src\a.cs:12", "the same backwards, received " + Selected(view));
        DragAfter(it, 3, Fixture.At(7, 0), Fixture.At(1, 1));
        Check(Selected(view) == Rows[0] + Environment.NewLine + Rows[1], "drag after a triple click extends by rows");
        DragAfter(it, 3, Fixture.At(1, 1), Fixture.At(7, 0));
        Check(Selected(view) == Rows[0] + Environment.NewLine + Rows[1], "the same upwards");
        DragAfter(it, 1, Fixture.At(4, 0), Fixture.At(9, 0));
        Check(Selected(view) == @"C:\src", "a drag after one click still extends by cells, received " + Selected(view));

        view.CanWrite = false;
        Clicks(it, 7, 0, 2);
        Check(Selected(view) == @"C:\src\a.cs:12", "a read-only pane selects words");
        it.Expect("clicks");
    }

    private static void CheckProgramMouse()
    {
        using var it = new Fixture();
        var view = it.View;
        it.Show(TerminalMouse.Buttons, alternate: true, rows: Rows);
        Clicks(it, 7, 0, 2);
        Check(!view.HasSelection && it.Sent.Count == 4, "the program gets a double click");
        it.Sent.Clear();
        Clicks(it, 7, 0, 2, RawInputModifiers.Shift);
        Check(Selected(view) == @"C:\src\a.cs:12", "Shift double click selects a word");
        Clicks(it, 7, 0, 3, RawInputModifiers.Shift);
        Check(Selected(view) == Rows[0], "Shift triple click selects the row");
        it.Expect("Shift clicks stay in AL");
    }

    private static void CheckDropOnPanes()
    {
        var folder = Directory.CreateTempSubdirectory("al-drop-").FullName;
        var file = Path.Combine(folder, "it's 100% #1 zażółć.txt");
        File.WriteAllText(file, "");
        var first = new SessionInfo(Guid.NewGuid(), "pwsh", 13001, 1, 1, true, false);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            var state = (WindowPaneState)typeof(TerminalWindow).GetField("paneState", Members)!.GetValue(window)!;
            Apply(window.Controller, first);
            window.RefreshInventory([first], first, connected: true);
            var screen = state.DisplayedScreen ?? throw new InvalidOperationException("No screen for primary pane.");
            var second = new SessionInfo(Guid.NewGuid(), "ssh", 13002, 1, 1, true, false);
            var primary = new WorkspacePane(screen, first.Id);
            var other = new WorkspacePane(Guid.NewGuid(), second.Id);
            if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, primary, other),
                    primary.PaneId, out var layout))
                throw new InvalidOperationException("Invalid split fixture.");
            var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", Members)!
                .CreateDelegate<Action<Guid>>(window);
            var split = new WorkspacePaneView(other, activate, TerminalTheme.Carbon);
            state.Views.Add(other.PaneId, split);
            Apply(split.Controller, second);
            typeof(TerminalWindow).GetMethod("ShowPaneLayout", Members)!.Invoke(window, [layout]);
            VisualConsistencyChecks.Flush(window);
            window.Terminal.Focus();

            List<string> received = [];
            split.Terminal.FilesDropped += paths => { received.AddRange(paths); return Task.CompletedTask; };
            Drop(window, split.Terminal, file, folder);
            Check(split.Terminal.IsFocused, "the pane under the pointer gets focus");
            Check(received.SequenceEqual([file, folder + Path.DirectorySeparatorChar]) ||
                received.SequenceEqual([file, folder]), "paths in drop order, received " + string.Join(" | ", received));
            Check(split.Terminal.Feedback.Text == DroppedPaths.Ssh, "the SSH refusal is in the pane, received " +
                split.Terminal.Feedback.Text);
            Check(window.Terminal.Feedback.Text != DroppedPaths.Ssh, "the other pane says nothing");

            // The same pane as a WSL terminal and a share: the owner passes the shell of the pane.
            Apply(split.Controller, second with { Shell = "wsl" });
            Refresh(split);
            Drop(window, split.Terminal, @"\\localhost\c$\Windows\win.ini");
            Check(split.Terminal.Feedback.Text is DroppedPaths.NoWslForm, "the WSL refusal, received " +
                split.Terminal.Feedback.Text);

            // A read-only pane refuses before anything is typed.
            Apply(split.Controller, second with { Shell = "pwsh", CanWrite = false, Epoch = 2 });
            Refresh(split);
            split.Terminal.Feedback.Reset();
            Drop(window, split.Terminal, file);
            Check(split.Terminal.Feedback.Text == "Read-only. Take control to drop files." && !split.Terminal.Pasting,
                "read-only refusal, received " + split.Terminal.Feedback.Text);

            // The primary pane, with control: the drop goes on the paste path. No host answers the write here.
            Drop(window, window.Terminal, file);
            Check(window.Terminal.IsFocused, "a drop moves focus back");
            Check(window.Terminal.Feedback.Text?.Contains("PASTE", StringComparison.Ordinal) == true,
                "a writable pane types the path, received " + window.Terminal.Feedback.Text);
            Directory.Delete(folder, true);
        }
        catch
        {
            Console.Error.WriteLine("The dropped files are kept in " + folder);
            throw;
        }
        finally
        {
            window.Close();
        }
    }

    private static void Apply(SessionController controller, SessionInfo session)
    {
        var state = (AttachmentState)typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
        state.Reset(session);
        state.Apply(new(session, new TerminalFrame(1, 40, 8, 0, 0, true, false, false, [], [])));
    }

    private static void Refresh(WorkspacePaneView pane)
    {
        typeof(WorkspacePaneView).GetMethod("Refresh", Members)!.Invoke(pane, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Drop(TopLevel window, TerminalView target, params string[] paths)
    {
        var data = new DataTransfer();
        foreach (var path in paths)
        {
            var read = Directory.Exists(path)
                ? Item(window.StorageProvider.TryGetFolderFromPathAsync(new Uri(path)))
                : Item(window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)));
            data.Add(DataTransferItem.CreateFile(read));
        }
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        foreach (var type in new[] { RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop })
            window.DragDrop(point, type, data, DragDropEffects.Copy);
        Dispatcher.UIThread.RunJobs();
    }

    private static IStorageItem Item<T>(Task<T?> read) where T : class, IStorageItem
    {
        for (var turn = 0; turn < 1000 && !read.IsCompleted; turn++) Dispatcher.UIThread.RunJobs();
        return read.IsCompletedSuccessfully && read.Result is { } item
            ? item : throw new InvalidOperationException("The headless window cannot make a storage item.");
    }

    // Presses at one place count as one, two and three clicks. A press elsewhere first starts the count again.
    private static void Clicks(Fixture it, int column, int row, int count,
        RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Restart(it, modifiers);
        for (var click = 0; click < count; click++) it.Click(column, row, modifiers);
    }

    private static void DragAfter(Fixture it, int clicks, Point from, Point to)
    {
        Restart(it, RawInputModifiers.None);
        for (var click = 1; click < clicks; click++)
        {
            it.Window.MouseDown(from, MouseButton.Left);
            it.Window.MouseUp(from, MouseButton.Left);
        }
        it.Drag(from, to);
    }

    private static void Restart(Fixture it, RawInputModifiers modifiers)
    {
        var sent = it.Sent.Count;
        it.Click(39, 7, modifiers);
        it.Sent.RemoveRange(sent, it.Sent.Count - sent);
    }

    private static string Selected(TerminalView view)
    {
        if (!view.HasSelection) return "nothing";
        var frame = (TerminalFrame)typeof(TerminalView).GetField("frame", Members)!.GetValue(view)!;
        var selection = (CellSelection)typeof(TerminalView).GetField("selection", Members)!.GetValue(view)!;
        return TerminalGrid.Copy(frame, selection);
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }
}
