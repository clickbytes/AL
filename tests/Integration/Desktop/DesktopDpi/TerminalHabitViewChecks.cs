using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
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
        CheckClipboardHabits();
        Console.WriteLine("PASS double and triple click, drag by words and rows, drop on the pane under the pointer, " +
            "copy on select and right-click paste");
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
        Clicks(it, 7, 3, 3);
        Check(!view.HasSelection, "a triple click on a blank row selects nothing");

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

    private static void CheckClipboardHabits()
    {
        using var it = new Fixture();
        var view = it.View;
        var pastes = 0;
        view.Paste += () =>
        {
            pastes++;
            return Task.CompletedTask;
        };
        var clipboard = it.Window.Clipboard!;
        string? Copied() => clipboard.TryGetTextAsync().GetAwaiter().GetResult();
        void Keep() => clipboard.SetTextAsync("kept").GetAwaiter().GetResult();
        void Use(bool copyOnSelect, bool rightClickPaste) => view.SetInputPreferences(new(
            ShortcutSelection.From(DesktopPreferences.Default), true, copyOnSelect, rightClickPaste, default));
        void RightClick(RawInputModifiers modifiers = RawInputModifiers.None) =>
            it.Click(2, 0, modifiers, MouseButton.Right);
        it.Show(TerminalMouse.None, rows: Rows);

        Use(false, false);
        Keep();
        it.Drag(Fixture.At(0, 0), Fixture.At(2, 0));
        Dispatcher.UIThread.RunJobs();
        Check(Copied() == "kept", "without the option a drag copies nothing");
        var menus = it.Menus;
        RightClick();
        Check(pastes == 0 && it.Menus == menus + 1, "without the option a right click opens the menu");

        foreach (var writable in new[] { true, false })
        {
            view.CanWrite = writable;
            Use(true, false);
            Keep();
            Clicks(it, 7, 0, 1);
            Check(Copied() == "kept", "a plain click leaves the clipboard");
            it.Drag(Fixture.At(0, 0), Fixture.At(2, 0));
            Dispatcher.UIThread.RunJobs();
            Check(view.HasSelection && Copied() == Selected(view), "copy on select copies the selection, " + Copied());

            Use(false, true);
            view.Feedback.Reset();
            pastes = 0;
            menus = it.Menus;
            RightClick();
            Dispatcher.UIThread.RunJobs();
            Check(it.Menus == menus && pastes == (writable ? 1 : 0), "a right click pastes where it can write");
            Check(writable || view.Feedback.Text == "Read-only", "a read-only pane says why, " + view.Feedback.Text);
            RightClick(RawInputModifiers.Shift);
            Check(it.Menus == menus + 1 && pastes == (writable ? 1 : 0), "Shift+right click opens the menu");
        }

        view.CanWrite = true;
        it.Show(TerminalMouse.Buttons, alternate: true, rows: Rows);
        it.Sent.Clear();
        pastes = 0;
        RightClick();
        Dispatcher.UIThread.RunJobs();
        Check(pastes == 0 && it.Sent.Count == 2, "a program that uses the mouse gets the right click");
        it.Sent.Clear();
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
            var state = (WindowPaneState)Field(window, "paneState");
            Apply(window.Controller, first);
            window.RefreshInventory([first], first, connected: true);
            var screen = state.DisplayedScreen ?? throw new InvalidOperationException("No screen for primary pane.");
            var second = new SessionInfo(Guid.NewGuid(), "pwsh", 13002, 1, 1, true, false);
            var primary = new WorkspacePane(screen, first.Id);
            var other = new WorkspacePane(Guid.NewGuid(), second.Id);
            if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, primary, other),
                    primary.PaneId, out var layout))
                throw new InvalidOperationException("Invalid split fixture.");
            var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", Members)!
                .CreateDelegate<Action<Guid>>(window);
            var split = new WorkspacePaneView(other, activate, TerminalTheme.Carbon, window.InputScopes);
            state.Views.Add(other.PaneId, split);
            Apply(split.Controller, second);
            typeof(TerminalWindow).GetMethod("ShowPaneLayout", Members)!.Invoke(window, [layout]);
            VisualConsistencyChecks.Flush(window);
            window.Terminal.Focus();
            Dispatcher.UIThread.RunJobs();

            // No host runs here, so the writes of both panes are recorded instead of sent.
            List<(string Pane, Guid Terminal, string Text)> written = [];
            void Record(string name, TerminalView view) => view.PasteWrite = (_, target, part) =>
            {
                written.Add((name, target.Id, part));
                return Task.FromResult(true);
            };
            Record("primary", window.Terminal);
            Record("split", split.Terminal);
            void Typed(string label, string name, Guid terminal, string text)
            {
                Check(written.SequenceEqual([(name, terminal, text)]),
                    label + " wrote " + string.Join(" + ", written.Select(write => write.Pane + ": " + write.Text)));
                written.Clear();
            }

            var quoted = "'" + file.Replace("'", "''") + "'";
            Drop(window, split.Terminal, file, folder);
            Typed("a drop on the pane that was not active", "split", second.Id, $"{quoted} '{folder}'");
            Check(split.Terminal.IsFocused, "the pane under the pointer gets focus");
            Drop(window, window.Terminal, file);
            Typed("a drop back on the first pane", "primary", first.Id, quoted);
            Check(window.Terminal.IsFocused, "a drop moves focus back");

            Apply(split.Controller, second with { Shell = "cmd" });
            Refresh(split);
            Drop(window, split.Terminal, file);
            Typed("the form of the shell of the pane", "split", second.Id, $"\"{file}\"");
            window.Terminal.Focus();
            Dispatcher.UIThread.RunJobs();

            void Refused(string reason, params string[] paths)
            {
                split.Terminal.Feedback.Reset();
                Drop(window, split.Terminal, paths.Length == 0 ? [file] : paths);
                Check(split.Terminal.Feedback.Text == reason, reason + " expected, received " + split.Terminal.Feedback.Text);
                Check(written.Count == 0, reason + " still wrote");
                Check(!split.Terminal.IsFocused, reason + " moved the focus");
            }
            void Become(SessionInfo session)
            {
                Apply(split.Controller, session);
                Refresh(split);
            }
            Become(second with { Shell = "ssh" });
            Refused(DroppedPaths.Ssh);
            Become(second with { Shell = "wsl" });
            Refused(DroppedPaths.NoWslForm, @"\\localhost\c$\Windows\win.ini");
            Become(second with { CanWrite = false, Epoch = 2 });
            Refused("Read-only. Take control to drop files.");
            Become(second with { Exited = true, Epoch = 3 });
            Refused("The terminal has ended.");
            Become(second with { Epoch = 4 });

            var search = (TerminalSearchPanel)Field(window, "search");
            search.Open(window.Terminal, "Terminal");
            Dispatcher.UIThread.RunJobs();
            Refused("Close Find to drop files.");
            Check(search.IsVisible, "a refused drop leaves Find open");
            search.Dismiss(false);

            var commands = (Control)Field(window, "alcPanel");
            typeof(TerminalWindow).GetMethod("OpenAlc", Members)!.Invoke(window, null);
            VisualConsistencyChecks.Flush(window);
            Check(commands.IsVisible, "the AL command console did not open");
            Refused("Close the AL command console to drop files.");
            typeof(TerminalWindow).GetMethod("RestoreAlcFocus", Members)!.Invoke(window, null);
            commands.IsVisible = false;
            window.Terminal.Focus();
            Dispatcher.UIThread.RunJobs();

            var palette = (Control)Field(window, "palette");
            typeof(TerminalWindow).GetMethod("TogglePalette", Members)!.Invoke(window, null);
            VisualConsistencyChecks.Flush(window);
            Check(palette.IsVisible, "the palette did not open");
            // The palette covers the window, so no pointer drop reaches a terminal. The pane still names what to close.
            split.Terminal.Feedback.Reset();
            Drop(window, split.Terminal, file);
            Check(written.Count == 0 && split.Terminal.Feedback.Text is null, "a drop went through the palette");
            _ = (Task)typeof(WorkspacePaneView).GetMethod("DropAsync", Members)!
                .Invoke(split, [new[] { file }])!;
            Dispatcher.UIThread.RunJobs();
            Check(split.Terminal.Feedback.Text == "Close the palette to drop files.",
                "the palette refusal, received " + split.Terminal.Feedback.Text);
            Check(written.Count == 0 && !split.Terminal.IsFocused && palette.IsVisible,
                "a drop refused for the palette changed something");
            typeof(TerminalWindow).GetMethod("TogglePalette", Members)!.Invoke(window, null);
            window.Terminal.Focus();
            Dispatcher.UIThread.RunJobs();

            _ = ConfirmationDialog.ShowAsync(window, TerminalTheme.Carbon, "Title", "Message", "Go",
                ConfirmationKind.Neutral);
            VisualConsistencyChecks.Flush(window);
            Drop(window, split.Terminal, file);
            Check(written.Count == 0, "a drop under a dialog was written");
            AlDialogHost.For(window).Cancel();
            VisualConsistencyChecks.Flush(window);

            CheckHeldKeys(window, split.Terminal, file, written);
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

    // While keys wait for a prompt key, a drop waits behind them.
    private static void CheckHeldKeys(TopLevel window, TerminalView view, string file,
        List<(string Pane, Guid Terminal, string Text)> written)
    {
        var kind = typeof(TerminalView).GetNestedType("HeldKeys", BindingFlags.NonPublic)!;
        var field = typeof(TerminalView).GetField("held", Members)!;
        view.Focus();
        Dispatcher.UIThread.RunJobs();
        var held = Activator.CreateInstance(kind, Members, null,
            [typeof(TerminalView).GetField("sourceId", Members)!.GetValue(view)], null)!;
        field.SetValue(view, held);
        Drop(window, view, file);
        Check(written.Count == 0, "a drop overtook held keys");
        typeof(TerminalView).GetMethod("Release", Members)!.Invoke(view, [held, false]);
        Dispatcher.UIThread.RunJobs();
        Check(written.Count == 1, "a drop after held keys was not typed");
        written.Clear();
    }

    private static object Field(TerminalWindow window, string name) =>
        typeof(TerminalWindow).GetField(name, Members)?.GetValue(window) ??
        typeof(TerminalWindow).GetProperty(name, Members)!.GetValue(window)!;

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
        // Near the top of the terminal: the AL command console covers the lower part of the window while it is open.
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 8), window)!.Value;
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
