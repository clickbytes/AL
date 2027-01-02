using System.Diagnostics;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

internal static class FileNavigationChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-navigation-").FullName;
        var window = new TerminalWindow(diagnostic: true) { Width = 1250, Height = 820 };
        try
        {
            var source = LocalFiles.CreateFolder(root, "Workspace");
            var destination = LocalFiles.CreateFolder(root, "Build");
            var server = LocalFiles.CreateFolder(source, "Server");
            var client = LocalFiles.CreateFolder(source, "Client");
            var serverConfig = Path.Combine(server, "app.config");
            File.WriteAllText(serverConfig, "test marker");
            File.WriteAllText(Path.Combine(client, "app.config"), "fixture");
            var first = Path.Combine(source, "a.txt");
            File.WriteAllText(first, "one");
            var largeJson = Path.Combine(source, "settings.json");
            var settings = Enumerable.Range(1, 1500).Select(i =>
                $"    {{ \"name\": \"workspace-{i}\", \"priority\": {i} }}");
            File.WriteAllText(largeJson, "[\n" + string.Join(",\n", settings) + "\n]");
            foreach (var file in new[] { "build.ps1", "Directory.Build.props", "README.md", "workspace.sln",
                         ".editorconfig", "appsettings.json", "project.csproj", "release.yml", "notes.md" })
                File.WriteAllText(Path.Combine(source, file), "sample");
            File.WriteAllText(Path.Combine(source, "b.txt"), "two");
            File.WriteAllText(Path.Combine(destination, "build.log"), "log");
            window.Show();
            window.Activate();
            var pane = ConnectedFixture.ShowScreen(window,
                new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false));
            Flush();
            pane.Terminal.Focus();
            KeyStroke(Key.M, PhysicalKey.M, RawInputModifiers.Control | RawInputModifiers.Shift);
            Wait(() => window.ShowingFiles && !View().Busy, "open");
            var left = Get<ListBox>("FilesLeftList");
            var right = Get<ListBox>("FilesRightList");
            Go("Left", source);
            KeyStroke(Key.Tab, PhysicalKey.Tab);
            Go("Right", source);
            Check(!Get<Button>("FilesActionF5").IsEnabled, "same-folder transfer blocked");
            Go("Right", destination);
            KeyStroke(Key.Tab, PhysicalKey.Tab);
            Select(left, first);
            Check(!Get<Button>("FilesLeftSortModified").IsVisible, "compact mode has no empty date column");
            KeyStroke(Key.D2, PhysicalKey.Digit2, RawInputModifiers.Control);
            var modified = Get<Button>("FilesLeftSortModified");
            Check(modified.IsVisible && modified.Bounds.Width > 0 &&
                Get<Button>("FilesLeftSortSize").Bounds.Right <= modified.Bounds.Left, "size and date headings cannot overlap");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "files-details");
            KeyStroke(Key.D1, PhysicalKey.Digit1, RawInputModifiers.Control);
            Click("FilesLeftNewTab");
            Wait(() => !View().Busy && Get<ComboBox>("FilesLeftTabs").ItemCount == 2, "create tab");
            Go("Left", server);
            Click("FilesLeftCloseTab");
            Wait(() => !View().Busy && View().Context.Left == source, "restore first tab");
            Select(left, first);
            var row = left.ContainerFromIndex(left.SelectedIndex)!;
            var start = row.TranslatePoint(new Point(90, 10), window)!.Value;
            var finish = right.TranslatePoint(new Point(60, 130), window)!.Value;
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(finish, RawInputModifiers.LeftMouseButton);
            window.MouseUp(finish, MouseButton.Left);
            Flush();
            Wait(() => AlDialogHost.For(window).IsOpen, "dragging between panels asks before copying");
            Escape();
            Wait(() => !View().Busy, "cancel drop");
            var occupied = Path.Combine(destination, "a.txt");
            Check(!File.Exists(occupied), "cancelled drag leaves the destination alone");
            File.WriteAllText(occupied, "keep");
            Select(left, first);
            KeyStroke(Key.F6, PhysicalKey.F6);
            Wait(() => !View().Busy, "all names taken");
            Check(Get<TextBlock>("FilesStatus").Text?.Contains("No available names") == true &&
                !AlDialogHost.For(window).IsOpen && !View().Copies.Running && File.Exists(first) &&
                File.ReadAllText(occupied) == "keep", "all conflicts prevent confirmation and transfer");
            File.Delete(occupied);
            Select(left, first);
            KeyStroke(Key.Space, PhysicalKey.Space);
            Check(Get<TextBlock>("FilesLeftCount").Text?.EndsWith("3 B") == true, "small marks retain their exact size");
            KeyStroke(Key.F, PhysicalKey.F, RawInputModifiers.Control);
            var filter = Get<TextBox>("FilesLeftFilter");
            Check(filter.IsKeyboardFocusWithin && string.IsNullOrEmpty(Get<TextBlock>("FilesStatus").Text),
                "panel filter gets focus and retires the previous transfer warning");
            filter.Text = "b.txt";
            Flush();
            Check(View().HiddenMarks && !Get<Button>("FilesActionF5").IsEnabled &&
                !Get<Button>("FilesActionF8").IsEnabled, "hidden marks block transfers and deletion");
            Escape();
            Check(window.ShowingFiles && View().SelectedPaths().SequenceEqual([first]), "marks restored");
            Select(left, first);
            KeyStroke(Key.Space, PhysicalKey.Space);
            KeyStroke(Key.F7, PhysicalKey.F7, RawInputModifiers.Alt);
            Check(filter.IsKeyboardFocusWithin && Get<CheckBox>("FilesLeftSubfolders").IsChecked == true,
                "deep search scope");
            filter.Text = "*.config";
            KeyStroke(Key.Enter, PhysicalKey.Enter);
            right.Focus();
            Wait(() => left.ItemCount == 2 && !left.GetVisualAncestors().OfType<FilePanel>().First().Scanning, "nested names");
            Check(right.IsKeyboardFocusWithin, "finishing a scan does not steal focus");
            Select(left, serverConfig);
            Check(View().Context.Here == server && !Get<Button>("FilesActionF6").IsEnabled, "real parent and read-only search");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "files-find");
            var appearance = window.Context.Theme.Appearance!;
            View().ApplyAppearance(appearance with { ReducedEffects = true });
            window.Width = 960;
            HeadlessScaling.SetScaling(window, 1.5);
            Flush();
            Check(Get<Button>("FilesLeftFind").Bounds.Width > 0 && Get<Button>("FilesRightFind").Bounds.Width > 0 &&
                Get<Button>("FilesLeftReveal").IsEffectivelyVisible && left.Bounds.Width > 0 && right.Bounds.Width > 0 &&
                View().Context.Row?.Path == serverConfig, "search and selection survive a narrower window at 150%");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1.5, "files-find-reduced");
            HeadlessScaling.SetScaling(window, 1);
            window.Width = 1250;
            View().ApplyAppearance(appearance);
            Flush();
            Click("FilesLeftReveal");
            Wait(() => !View().Busy && View().Context.Left == server, "reveal in folder");
            Check(View().Context.Row?.Path == serverConfig, "revealed cursor");
            KeyStroke(Key.Left, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
            Wait(() => !View().Busy && View().Context.Left == source, "back to results");
            Check(View().Context.Row?.Path == serverConfig && filter.Text == "*.config", "match restored");
            Escape();
            Check(window.ShowingFiles, "first escape leaves search only");
            KeyStroke(Key.F7, PhysicalKey.F7, RawInputModifiers.Alt | RawInputModifiers.Shift);
            filter.Text = "test marker";
            Get<TextBox>("FilesLeftNameMask").Text = "*.config";
            KeyStroke(Key.Enter, PhysicalKey.Enter);
            Wait(() => !left.GetVisualAncestors().OfType<FilePanel>().First().Scanning, "content scan");
            Check(View().Context.Row is { MatchLine: 1 } contentMatch && contentMatch.Path == serverConfig,
                "content search with a filename mask");
            Escape();
            Select(left, first);
            KeyStroke(Key.D3, PhysicalKey.Digit3, RawInputModifiers.Control);
            Wait(() => Get<FileSideView>("FilesSideView").IsVisible, "side preview");
            Wait(() => Get<FileSideView>("FilesSideView").GetVisualDescendants().OfType<SelectableTextBlock>()
                .Any(), "side preview text");
            Check(Get<SelectableTextBlock>("QuickLookText").Text == "one", "side preview uses the selected plain text");
            Select(left, largeJson);
            Wait(() => Get<TextBlock>("FilesPreviewSummary").Text?.Contains("64K") == true, "clipped text notice");
            Check(!Get<Button>("FilesActionF5").IsVisible && !Get<Button>("FilesActionF6").IsVisible &&
                Get<SelectableTextBlock>("QuickLookText").LineHeight >= 18, "preview uses a reduced command strip and spaced code");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "files-preview");
            Escape();
            Check(window.ShowingFiles && View().Context.Right == destination && Get<Button>("FilesActionF5").IsVisible,
                "side view preserves destination and restores transfers");
            Click("FilesSwap");
            Check(View().Context.Right == source && View().Context.Left == destination && !View().Context.OnLeft,
                "swap follows active folder");
            KeyStroke(Key.D4, PhysicalKey.Digit4, RawInputModifiers.Control);
            Wait(() => Get<TreeView>("FilesTree").GetVisualDescendants().OfType<TextBlock>()
                .Any(label => label.Text == "Server"), "expand tree");
            Escape();
            Escape();
            Wait(() => !window.ShowingFiles, "close overlay");
            Directory.Delete(root, true);
            Console.WriteLine("PASS Files local filter, marks, focus, search, reveal, return, swap, side preview and tree");
        }
        catch
        {
            Console.Error.WriteLine("Files navigation data kept in " + root);
            throw;
        }
        finally { window.Close(); }

        FilesView View() => window.GetVisualDescendants().OfType<FilesView>().Single();
        T Get<T>(string name) where T : Control => View().GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
        void Flush() => VisualConsistencyChecks.Flush(window);
        void Click(string name)
        {
            Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }
        void Go(string side, string folder)
        {
            KeyStroke(Key.L, PhysicalKey.L, RawInputModifiers.Control);
            Get<TextBox>("Files" + side + "Path").Text = folder;
            KeyStroke(Key.Enter, PhysicalKey.Enter);
            Wait(() => !View().Busy && Get<ListBox>("Files" + side + "List").IsKeyboardFocusWithin, "address " + side);
        }
        void Select(ListBox list, string path)
        {
            list.SelectedItem = list.Items.Cast<FileEntry>().Single(entry => entry.Path == path);
            list.Focus();
            Flush();
        }
        void Escape() => KeyStroke(Key.Escape, PhysicalKey.Escape);
        void KeyStroke(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            window.KeyPress(key, modifiers, physical, "");
            window.KeyRelease(key, modifiers, physical, "");
            Flush();
        }
        void Wait(Func<bool> done, string operation)
        {
            var watch = Stopwatch.StartNew();
            while (!done())
            {
                Check(watch.Elapsed < CheckLimits.Hang, "timeout during " + operation);
                Flush();
                Thread.Sleep(5);
            }
            Flush();
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
