using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

internal static class TerminalLocationViewChecks
{
    internal static void Run()
    {
        CheckHitLifetime();
        var window = new TerminalWindow(diagnostic: true) { Width = 1080, Height = 680 };
        var root = Directory.CreateTempSubdirectory("al-locations-").FullName;
        try
        {
            var file = Path.Combine(root, "Program source.cs");
            File.WriteAllText(file, "first\nabsolute diagnostic\nlast");
            File.WriteAllText(Path.Combine(root, "Relative.cs"), "first\nrelative diagnostic\nlast");
            var diagnostic = $"\"{file}\"(2,3): error CS0103";
            var frame = new TerminalFrame(1, diagnostic.Length + 8, 8, 0, 3, true, false, false,
                [new(0, 0, diagnostic, 0, 0), new(1, 0, @".\Relative.cs:2:3", 0, 0)], []);
            var primary = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            var second = primary with { Id = Guid.NewGuid(), ProcessId = 12001 };
            window.Show();
            window.Activate();
            ConnectedFixture.ShowScreen(window, primary);
            var split = ConnectedFixture.ShowSplit(window, primary, second, frame);
            var terminal = split.Terminal;
            terminal.Show(frame);
            Flush();
            terminal.Focus();
            Flush();
            var dialog = AlDialogHost.For(window);
            var point = terminal.TranslatePoint(new Point(TerminalGrid.Inset + 30, TerminalGrid.Inset + 5), window)!.Value;
            window.MouseMove(point, RawInputModifiers.Control);
            Check(terminal.HoveredTarget == file + ":2:3", "Ctrl hover shows the file and position");
            window.MouseDown(point, MouseButton.Left, RawInputModifiers.Control);
            window.MouseUp(point, MouseButton.Left, RawInputModifiers.Control);
            Preview("absolute diagnostic");

            Press(Key.OemPeriod, PhysicalKey.Period, RawInputModifiers.Control);
            Wait(() => Choices()?.ItemsSource?.OfType<ToolChoice>().Any(c => c.Title == "Scratchpad") == true,
                "Ctrl+. opens context actions");
            Pick("Scratchpad");
            Wait(() => Notes() is not null, "scratchpad opens from context");
            Notes()!.Text = "draft input";
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => terminal.IsFocused && !dialog.IsOpen, "scratchpad restores focus");
            Command("Scratchpad");
            Wait(() => Notes()?.Text == "draft input", "scratchpad keeps notes in this session");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => !dialog.IsOpen, "scratchpad closed");
            Command("Port Explorer");
            Wait(() => Choices()?.ItemsSource?.OfType<ToolChoice>().Any(c => c.Title == "Refresh") == true,
                "local TCP listeners available");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => !dialog.IsOpen && terminal.IsFocused, "port explorer returns to pane");
            Command("Watch this terminal");
            Wait(() => dialog.GetVisualDescendants().OfType<TextBox>().Any(box => box.Name == "WatchText"), "watch rules");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => !dialog.IsOpen && terminal.IsFocused, "cancel before subscribing");
            Command("Compiler diagnostics");
            Wait(() => dialog.GetVisualDescendants().OfType<ListBox>().Any(list => list.Name == "OutputChoices"), "diagnostic list");
            var diagnostics = dialog.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "OutputChoices");
            Check(diagnostics.SelectedItem is OutputDiagnostic item && item.Location.Path == file,
                "compiler diagnostic has the absolute source path");
            Press(Key.Enter, PhysicalKey.Enter);
            Preview("absolute diagnostic");
            terminal.SelectLoadedText();
            Command("Send to");
            Wait(() => Choices()?.ItemsSource?.OfType<ToolChoice>().Any(c => c.Title == "Scratchpad") == true,
                "send selection destinations");
            Pick("Scratchpad");
            Wait(() => Notes()?.Text?.Contains(diagnostic) == true && Notes()?.Text?.StartsWith("draft input") == true,
                "selected output appended to the note");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => !dialog.IsOpen && terminal.IsFocused, "send selection returns to pane");
            if (terminal.HasSelection) Press(Key.Escape, PhysicalKey.Escape);
            CheckTaskReview();

            FindLocations();
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => !dialog.IsOpen && terminal.IsFocused, "Escape returns to the source pane");
            var saved = window.AppearanceUi.CommandsForLocation(window.PaneUi.ActivePaneHandle()!, new(file));
            var revealCommand = saved.Common.Single(action => action.Title == "Reveal in Files");
            var copyCommand = saved.Common.Single(action => action.Title == "Copy path");
            var features = window.settings.Current.Features;
            window.Options.Features.Apply(features.With(DesktopFeature.Files, false));
            window.Browser.Enabled = false;
            FindLocations();
            Check(dialog.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Open")).IsEnabled == false,
                "disabling Files keeps the location picker available for copying only");
            Press(Key.Down, PhysicalKey.ArrowDown);
            dialog.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Copy"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(() => !dialog.IsOpen && window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult() == @".\Relative.cs:2:3",
                "copy printed location without resolving its folder");
            window.Options.Features.Apply(features);
            window.Browser.Enabled = true;
            Check(saved.Open is { } preview && !preview.Current() && !revealCommand.Current() && copyCommand.Current(),
                "re-enabling Files must not revive old file commands or disable ordinary copying");
            FindLocations();
            dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "LocationFilter").Text = "Relative.cs";
            Wait(() => Locations()?.ItemCount == 1, "list filters to the relative path");
            Press(Key.Enter, PhysicalKey.Enter);
            TextBox? Folder() => dialog.GetVisualDescendants().OfType<TextBox>().SingleOrDefault(box => box.Name == "LocationBase");
            Wait(() => Folder() is not null, "relative path needs a base folder");
            Folder()!.Text = root;
            Flush();
            Press(Key.Enter, PhysicalKey.Enter);
            Preview("relative diagnostic");

            // Shift keeps the click in AL even when right-click paste is enabled.
            window.MouseMove(point, RawInputModifiers.Shift);
            window.MouseDown(point, MouseButton.Right, RawInputModifiers.Shift);
            window.MouseUp(point, MouseButton.Right, RawInputModifiers.Shift);
            var menu = split.ContextMenu!;
            Wait(() => menu.IsOpen, "pane menu");
            var reveal = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Reveal in Files"));
            reveal.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            Wait(() => window.ShowingFiles && window.GetVisualDescendants().OfType<FilesView>()
                .Any(view => !view.Busy && view.Context.Row?.Path == file), "Reveal in Files selects the printed file");
            Command("Add to file basket");
            Wait(() => window.Notices.History.Any(n => n.Text.Contains("in the basket")), "added to basket");
            Command("File basket");
            Wait(() => Choices()?.ItemsSource?.OfType<ToolChoice>().Any(c => c.Detail == file) == true, "basket contains selected file");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(() => !dialog.IsOpen && window.ShowingFiles, "basket returns to Files");
            Press(Key.Escape, PhysicalKey.Escape);
            Check(!window.ShowingFiles && terminal.IsFocused, "Files returns to the source pane");
            window.FileTools.Collection.Remember(root);
            Command("Recent folders");
            Wait(() => Choices()?.ItemsSource?.OfType<ToolChoice>().Any(c => c.Title == root) == true, "saved folder");
            window.Options.Features.Apply(features.With(DesktopFeature.Files, false));
            window.Browser.Enabled = false;
            window.Options.Features.Apply(features);
            window.Browser.Enabled = true;
            Pick(root);
            Wait(() => !dialog.IsOpen && terminal.IsFocused, "retired folder selection returns to terminal");
            Check(!window.ShowingFiles && window.FileTools.Collection.Basket.Contains(file),
                "an old folder action neither opened Files nor changed the basket");
            ConnectedFixture.SetCurrent(split.Controller, second with { Shell = "ssh" }, frame);
            window.MouseMove(point, RawInputModifiers.Control);
            window.MouseDown(point, MouseButton.Left, RawInputModifiers.Control);
            window.MouseUp(point, MouseButton.Left, RawInputModifiers.Control);
            Flush();
            Check(!dialog.IsOpen && window.Notices.History.Any(notice => notice.Text.Contains("SSH or WSL")),
                "an SSH terminal cannot open a printed local path");
            Directory.Delete(root, true);
            Console.WriteLine("PASS terminal location hover, diagnostics, scratchpad, ports, watch cancellation, Send to, Files reveal and basket");

            ListBox? Locations() => dialog.GetVisualDescendants().OfType<ListBox>().SingleOrDefault(list => list.Name == "ScreenLocations");

            TextBox? Notes() => dialog.GetVisualDescendants().OfType<TextBox>().SingleOrDefault(box => box.Name == "SessionNotes");
            void CheckTaskReview()
            {
                var host = AlDialogHost.For(window);
                Button? Find(string title) => host.GetVisualDescendants().OfType<Button>()
                    .SingleOrDefault(b => (b.Content as string)?.StartsWith(title, StringComparison.Ordinal) == true);
                void Click(string title)
                {
                    Wait(() => Find(title)?.IsEffectivelyEnabled == true, "review action " + title);
                    Find(title)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Flush();
                }
                Command("Task review");
                Click("Problems");
                Click("Collect from screen");
                Click("Add to context");
                Click("Context  1");
                Wait(() => host.GetVisualDescendants().OfType<SelectableTextBlock>()
                    .Any(t => t.Name == "ReviewPreview" && t.Text?.Contains("CS0103") == true),
                    "compiled diagnostic in the handoff preview");
                Click("New task");
                TextBox? NameInput() => host.GetVisualDescendants().OfType<TextBox>().SingleOrDefault(b => b.Name == "WorkspaceSnapshotName");
                Wait(() => NameInput() is not null, "new task name");
                NameInput()!.Text = "Two";
                Press(Key.Enter, PhysicalKey.Enter);
                Wait(() => Find("Context  0") is not null, "new task has no inherited context");
                var task = host.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == "ReviewTask");
                task.SelectedIndex = 0;
                Click("Context  1");
                Click("Send to");
                Wait(() => Choices()?.ItemCount > 0, "task handoff requires a destination");
                Press(Key.Escape, PhysicalKey.Escape);
                Wait(() => !host.IsOpen && terminal.IsFocused, "cancel task handoff restores source focus");
                Console.WriteLine("PASS task review, screen diagnostics, context preview, new task, switch and cancel");
            }

            ListBox? Choices() => dialog.GetVisualDescendants().OfType<ListBox>().SingleOrDefault(list => list.Name == "ToolChoices");

            void Pick(string name)
            {
                var list = Choices()!;
                list.SelectedItem = list.ItemsSource!.OfType<ToolChoice>().Single(c => c.Title == name);
                dialog.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Select"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            void Command(string name)
            {
                Press(Key.P, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
                window.GetVisualDescendants().OfType<CommandPalette>().Single()
                    .GetVisualDescendants().OfType<TextBox>().Single().Text = name;
                Flush();
                Press(Key.Enter, PhysicalKey.Enter);
            }

            void FindLocations()
            {
                Command("Find locations on screen");
                Wait(() => Locations()?.ItemCount == 2, "palette lists both visible file locations");
            }

            void Preview(string expected)
            {
                Wait(() => dialog.GetVisualDescendants().OfType<SelectableTextBlock>()
                    .Any(label => label.Text?.Contains(expected) == true), "preview of " + expected);
                Check(dialog.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text?.Contains("Line 2, column 3") == true),
                    "preview identifies the diagnostic line and column");
                Press(Key.Escape, PhysicalKey.Escape);
                Wait(() => !dialog.IsOpen && terminal.IsFocused, "preview returns to the source pane");
            }
        }
        catch
        {
            Console.Error.WriteLine("Terminal location check data kept in " + root);
            throw;
        }
        finally { window.Close(); }

        void Flush() => VisualConsistencyChecks.Flush(window);

        void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            window.KeyPress(key, modifiers, physical, "");
            window.KeyRelease(key, modifiers, physical, "");
            Flush();
        }

        void Wait(Func<bool> done, string operation)
        {
            SubstituteSessionHost.WaitUntil(done, "Terminal locations: " + operation);
            Flush();
        }
    }

    private static void CheckHitLifetime()
    {
        using var it = new TerminalMouseViewChecks.Fixture();
        var view = it.View;
        TerminalLocation? opened = null;
        view.OpenPath = file => { opened = file; return Task.CompletedTask; };
        it.Show(TerminalMouse.None, rows: ["localhost:5173  src/main.rs:20:3"]);
        it.Click(2, 0, RawInputModifiers.Control);
        Check(it.Opened.SequenceEqual(["http://localhost:5173"]), "bare localhost uses the web opener");
        it.Click(18, 0, RawInputModifiers.Control);
        Check(opened == new TerminalLocation("src/main.rs", 20, 3), "second target in the same row");
        it.Show(TerminalMouse.None, rows: ["localhost:8080  output.log"]);
        Check(view.HoveredTarget == "output.log", "moving output invalidates the hovered row");
        it.Click(18, 0, button: MouseButton.Right);
        Check(view.TakeContextHit()?.Location?.Path == "output.log" && view.TakeContextHit() is null,
            "an opened menu consumes the pointer target once");
        it.Click(18, 0, button: MouseButton.Right);
        view.Show(null);
        Check(view.TakeContextHit() is null, "an old pane cannot supply a new pane's menu");
        it.Show(TerminalMouse.Buttons, rows: ["output.log"]);
        it.Click(3, 0, button: MouseButton.Right);
        Check(view.TakeContextHit() is null, "a program mouse event leaves no menu target");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Terminal location check failed for " + label);
    }
}
