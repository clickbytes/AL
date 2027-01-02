using System.Diagnostics;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

internal static class FilesViewChecks
{
    internal static void Run()
    {
        const RawInputModifiers shortcut = RawInputModifiers.Control | RawInputModifiers.Shift;
        var root = Directory.CreateTempSubdirectory("al-files-ui-").FullName;
        var window = new TerminalWindow(diagnostic: true) { Width = 1040, Height = 680 };
        try
        {
            var source = LocalFiles.CreateFolder(root, "source");
            var target = LocalFiles.CreateFolder(root, "destination");
            var file = Path.Combine(source, "it's ready.txt");
            File.WriteAllText(file, "hello");
            File.WriteAllText(Path.Combine(source, "second.txt"), "another");
            window.Show();
            window.Activate();
            var primary = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            var second = primary with { Id = Guid.NewGuid(), ProcessId = 12001 };
            var first = ConnectedFixture.ShowScreen(window, primary);
            var split = ConnectedFixture.ShowSplit(window, primary, second);
            VisualConsistencyChecks.Flush(window);
            split.Terminal.Focus();
            var writes = new List<(Guid Id, string Text)>();
            split.Terminal.PasteWrite = first.Terminal.PasteWrite = (_, session, part) =>
            {
                writes.Add((session.Id, part));
                return Task.FromResult(true);
            };

            Press(Key.M, PhysicalKey.M, shortcut);
            Wait(() => window.ShowingFiles && !Page().Busy, "Files shortcut");
            var left = Panel("Left");
            var right = Panel("Right");
            Check(left.IsKeyboardFocusWithin, "the first panel takes focus");
            Check(split.Terminal.IsEffectivelyVisible && !split.Terminal.IsEffectivelyEnabled &&
                split.Terminal.GetVisualAncestors().All(parent => parent.Opacity > 0),
                "the split stays visible without taking input under Files");
            GoTo("Left", source);
            Press(Key.Tab, PhysicalKey.Tab);
            Check(right.IsKeyboardFocusWithin, "Tab goes to the right panel");
            GoTo("Right", target);
            Press(Key.Tab, PhysicalKey.Tab);
            Check(left.IsKeyboardFocusWithin, "Tab returns to the left panel");
            CheckPopup(window, Page(), left);
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "files");
            var dialog = AlDialogHost.For(window);
            Press(Key.F3, PhysicalKey.F3);
            Wait(() => dialog.IsOpen, "preview");
            Check(dialog.GetVisualDescendants().OfType<SelectableTextBlock>().Any(label => label.Text == "hello"),
                "F3 shows the current file");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => window.ShowingFiles && !Page().Busy && !dialog.IsOpen, "close preview");
            Press(Key.Enter, PhysicalKey.Enter);
            Wait(() => dialog.IsOpen, "review file launch");
            Check(!dialog.GetVisualDescendants().OfType<Button>().Any(button => button.IsDefault),
                "opening a file requires a deliberate choice");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => window.ShowingFiles && !Page().Busy && !dialog.IsOpen, "cancel file launch");
            Press(Key.F8, PhysicalKey.F8);
            Wait(() => dialog.IsOpen, "review deletion");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => !Page().Busy && !dialog.IsOpen, "cancel deletion");
            Check(File.Exists(file) && left.IsKeyboardFocusWithin, "cancel leaves the file and focus intact");
            Press(Key.Space, PhysicalKey.Space);
            var cursor = left.SelectedIndex;
            void DockButton(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            DockButton("FilesDock");
            Wait(() => !window.ShowingFiles && window.GetVisualDescendants().OfType<ListBox>()
                .Any(list => list.Name == "FilesDockList" && list.IsEffectivelyVisible && list.SelectedIndex == cursor),
                "dock the active file panel");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "dock-files");
            var dockPreview = window.Panels.dockFiles.Capture();
            window.Panels.dockFiles.InvalidatePending();
            Check(!dockPreview(), "invalidating the Files dock retires a saved preview");
            DockButton("DockFilesExpand");
            Wait(() => window.ShowingFiles && !Page().Busy, "expand docked panel");
            Check(Page().SelectedPaths(true).SequenceEqual([file]) && left.SelectedIndex == cursor &&
                Page().Context.Here == source, "file marks, cursor and folder survive docking");
            Press(Key.F5, PhysicalKey.F5);
            Wait(() => dialog.IsOpen, "old copy confirmation");
            window.Browser.Enabled = false;
            dialog.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(() => !Page().Busy && !dialog.IsOpen, "stale confirmation");
            Check(Directory.GetFiles(target).Length == 0 && !Page().Copies.Running,
                "disabling Files before accepting the review blocks the copy");
            window.Browser.Enabled = true;
            Press(Key.F5, PhysicalKey.F5);
            Wait(() => dialog.IsOpen, "copy confirmation");
            dialog.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(() => !Page().Busy && !Page().Copies.Running, "copy");
            Check(File.ReadAllText(Path.Combine(target, Path.GetFileName(file))) == "hello" &&
                Directory.GetFiles(target).Length == 1, "the marked file alone was copied");
            Press(Key.P, PhysicalKey.P, shortcut);
            var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
            var results = palette.GetVisualDescendants().OfType<ListBox>().Single();
            Check(results.Items.OfType<ListBoxItem>().First(item => item.Name == "PaletteResult")
                .GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == "Files"),
                "Files actions appear before global results");
            var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
            search.Text = "Copy path";
            VisualConsistencyChecks.Flush(window);
            Check(palette.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                label.Name == "PaletteResultTarget" && label.Text == Path.Combine(source, "second.txt")),
                "Copy path follows the cursor, independent of marks");
            search.Text = "Preview file";
            VisualConsistencyChecks.Flush(window);
            Press(Key.Enter, PhysicalKey.Enter);
            Wait(() => dialog.IsOpen, "preview from Files palette");
            Check(dialog.GetVisualDescendants().OfType<SelectableTextBlock>().Any(label => label.Text == "another"),
                "palette previews the cursor row");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => !Page().Busy && !dialog.IsOpen, "close palette preview");
            Press(Key.F10, PhysicalKey.F10, RawInputModifiers.Shift);
            Check(window.FocusManager?.GetFocusedElement() is MenuItem, "keyboard menu");
            Press(Key.Escape, PhysicalKey.Escape);
            Check(window.ShowingFiles && left.IsKeyboardFocusWithin, "Escape dismisses only the menu");
            var point = right.ContainerFromIndex(1)!.TranslatePoint(new Point(42, 10), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Right);
            window.MouseUp(point, MouseButton.Right);
            VisualConsistencyChecks.Flush(window);
            Check(window.FocusManager?.GetFocusedElement() is MenuItem && !Page().Context.OnLeft &&
                Page().Context.PathToCopy == Path.Combine(target, Path.GetFileName(file)), "right click targets the clicked row");
            Press(Key.Escape, PhysicalKey.Escape);
            Check(right.IsKeyboardFocusWithin, "right click restores focus to that panel");
            Press(Key.Tab, PhysicalKey.Tab);
            Press(Key.Escape, PhysicalKey.Escape);
            Check(!window.ShowingFiles && split.Terminal.IsFocused && writes.Count == 0, "Escape restores the split without input");
            Press(Key.P, PhysicalKey.P, shortcut);
            window.GetVisualDescendants().OfType<CommandPalette>().Single()
                .GetVisualDescendants().OfType<TextBox>().Single().Text = "Open Files";
            VisualConsistencyChecks.Flush(window);
            Press(Key.Enter, PhysicalKey.Enter);
            Wait(() => window.ShowingFiles && !Page().Busy, "reopen from the palette");
            Check(Panel("Left").SelectedIndex == 2 && Panel("Right").ItemCount == 2, "folders and cursor survive a round trip");
            Press(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);
            Wait(() => writes.Count > 0, "path insertion");
            Check(writes.SequenceEqual([(second.Id, "'" + file.Replace("'", "''") + "'")]) &&
                split.Terminal.IsFocused, "quoted path, no Enter, original terminal only");

            Press(Key.M, PhysicalKey.M, shortcut);
            Wait(() => window.ShowingFiles && !Page().Busy, "reopen before a control change");
            ConnectedFixture.SetCurrent(split.Controller, second with { Epoch = 2 });
            Press(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);
            Check(window.ShowingFiles && writes.Count == 1, "changed writer refused");
            Press(Key.M, PhysicalKey.M, shortcut);
            Check(!window.ShowingFiles, "shortcut toggles the popup");
            window.GetVisualDescendants().OfType<PaneFooter>().Single(footer => footer != split.Footer)
                .OpenFolder!(target);
            Wait(() => window.ShowingFiles && !Page().Busy, "footer folder");
            Check(Panel("Left").SelectedItem is FileEntry selected && Path.GetDirectoryName(selected.Path) == target,
                "footer opens the requested folder on the left");
            var outside = Page().TranslatePoint(new Point(3, 3), window)!.Value;
            window.MouseMove(outside);
            window.MouseDown(outside, MouseButton.Left);
            window.MouseUp(outside, MouseButton.Left);
            VisualConsistencyChecks.Flush(window);
            Check(!window.ShowingFiles && first.Terminal.IsFocused && writes.Count == 1,
                "clicking the backdrop returns to the clicked pane without writing");
            Directory.Delete(root, true);
            Console.WriteLine("PASS Files navigation, marked copy, split focus, quoted insertion and stale target");
        }
        catch
        {
            Console.Error.WriteLine("Files view check data kept in " + root);
            throw;
        }
        finally { window.Close(); }

        FilesView Page() => window.GetVisualDescendants().OfType<FilesView>().Single();
        ListBox Panel(string side) => Page().GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == $"Files{side}List");

        void GoTo(string side, string folder)
        {
            Press(Key.L, PhysicalKey.L, RawInputModifiers.Control);
            var field = Page().GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == $"Files{side}Path");
            Check(field.IsKeyboardFocusWithin, side + " address");
            field.Text = folder;
            Press(Key.Enter, PhysicalKey.Enter);
            Wait(() => !Page().Busy && Panel(side).IsKeyboardFocusWithin, "open " + side);
        }

        void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            window.KeyPress(key, modifiers, physical, "");
            window.KeyRelease(key, modifiers, physical, "");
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
            VisualConsistencyChecks.Flush(window);
        }
    }

    private static void CheckPopup(TerminalWindow window, FilesView view, ListBox active)
    {
        var popup = view.GetVisualDescendants().OfType<FilesPopup>().Single();
        var normal = popup.Bounds;
        Check(normal.X > 10 && normal.Y > 10 && Math.Abs(2 * normal.X + normal.Width - view.Bounds.Width) < 2,
            "Files floats in the middle of the terminal");
        var expand = popup.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "FilesExpand");
        expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VisualConsistencyChecks.Flush(window);
        Check(popup.Bounds.Width > normal.Width && popup.Bounds.Height > normal.Height, "expand Files");
        expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VisualConsistencyChecks.Flush(window);
        Check(popup.Bounds == normal && active.IsKeyboardFocusWithin, "restore size and list focus");
        foreach (var theme in TerminalTheme.All)
        {
            VisualConsistencyChecks.SetTheme(window, theme);
            VisualConsistencyChecks.Flush(window);
            VisualConsistencyChecks.ExpectFieldSizes(popup, "Files");
            Check(popup.Bounds == normal, "changing theme keeps Files in place");
        }
        VisualConsistencyChecks.SetTheme(window, TerminalTheme.Carbon);
        VisualConsistencyChecks.Flush(window);
        var title = popup.GetVisualDescendants().OfType<DockPanel>().Single(panel => panel.Name == "FilesTitle");
        var start = title.TranslatePoint(new Point(64, 10), window)!.Value;
        var finish = start + new Vector(130, 90);
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(finish, RawInputModifiers.LeftMouseButton);
        window.MouseUp(finish, MouseButton.Left);
        VisualConsistencyChecks.Flush(window);
        Check(popup.Bounds.X > normal.X && popup.Bounds.Y > normal.Y && popup.Bounds.Size == normal.Size &&
            popup.Bounds.Right < view.Bounds.Width && popup.Bounds.Bottom < view.Bounds.Height, "drag within the workspace");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Files view check failed for " + label);
    }
}
