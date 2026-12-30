using System.Collections.Concurrent;
using AL.Agents;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

internal static class FilesLaunchChecks
{
    internal static void Run()
    {
        using var host = new SubstituteSessionHost();
        var terminals = new SubstituteTerminals();
        var initial = terminals.Add(idle: true);
        var starts = new ConcurrentQueue<string?>();
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pause = false;
        host.Answers = async (request, reply) =>
        {
            if (request.Op != "create.folder") return await terminals.AnswerAsync(request, reply);
            starts.Enqueue(request.WorkingDirectory);
            if (Volatile.Read(ref pause)) await resume.Task;
            return reply with { Info = terminals.Add(idle: true) };
        };
        var window = new TerminalWindow(diagnostic: true) { Width = 1080, Height = 680 };
        window.PaneConnecting = controller => host.Serve(controller);
        var root = Directory.CreateTempSubdirectory("al-files-launch-").FullName;
        try
        {
            var left = LocalFiles.CreateFolder(root, "first folder");
            var child = LocalFiles.CreateFolder(left, "selected");
            var right = LocalFiles.CreateFolder(root, "other folder");
            window.Show();
            window.Activate();
            host.Serve(window.Controller);
            SubstituteSessionHost.Wait(window.Controller.StartAsync());
            SubstituteSessionHost.Wait(window.Controller.AttachAsync(initial.Id, keepTabs: true));
            SubstituteSessionHost.Wait(window.Controller.ClaimIfFreeAsync());
            SubstituteSessionHost.WaitUntil(() => window.Controller.Frame is not null, "Missing initial terminal");
            window.Terminal.Focus();
            Press(Key.M, PhysicalKey.M, RawInputModifiers.Control | RawInputModifiers.Shift);
            var view = window.GetVisualDescendants().OfType<FilesView>().Single();
            WaitForFiles();
            var panels = view.GetVisualDescendants().OfType<FilePanel>().ToArray();
            panels[0].Show(LocalFiles.Read(left), child);
            panels[1].Show(LocalFiles.Read(right));
            panels[0].FocusList();
            var dialog = AlDialogHost.For(window);
            Press(Key.OemPeriod, PhysicalKey.Period, RawInputModifiers.Control);
            Check(window.FocusManager?.GetFocusedElement() is MenuItem, "Ctrl+. opens the actions menu");
            Press(Key.Enter, PhysicalKey.Enter);
            Check(dialog.IsOpen && dialog.GetVisualDescendants().OfType<TextBlock>()
                .Any(label => label.Text?.Contains(child) == true), "terminal menu action shows the child folder");
            Press(Key.Escape, PhysicalKey.Escape);
            WaitForFiles();
            CheckAccountChoice(window, root, child, Choose);
            WaitForFiles();
            Choose("New session here");
            Check(dialog.GetVisualDescendants().OfType<TextBox>().Any(box => box.Text == "selected") &&
                dialog.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == child), "session folder and name");
            Press(Key.Escape, PhysicalKey.Escape);
            WaitForFiles();
            Choose("Split terminal here");
            Check(dialog.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text?.Contains(child) == true),
                "split confirmation shows the selected folder");
            Press(Key.Escape, PhysicalKey.Escape);
            WaitForFiles();
            Check(starts.IsEmpty, "cancel starts nothing");
            Choose("Open both folders");
            Accept();
            SubstituteSessionHost.WaitUntil(() => !view.Busy, "The new screen did not finish opening");
            Check(starts.SequenceEqual([left, right]) && !window.ShowingFiles,
                "both panel folders in order, ignoring the highlighted child");
            Press(Key.M, PhysicalKey.M, RawInputModifiers.Control | RawInputModifiers.Shift);
            WaitForFiles();
            Choose("Split terminal here");
            Accept();
            SubstituteSessionHost.WaitUntil(() => !view.Busy, "The split did not finish");
            Check(starts.SequenceEqual([left, right, child]) && !window.ShowingFiles, "split in the selected child");
            Press(Key.M, PhysicalKey.M, RawInputModifiers.Control | RawInputModifiers.Shift);
            WaitForFiles();
            Choose("Open both folders");
            Volatile.Write(ref pause, true);
            Accept();
            SubstituteSessionHost.WaitUntil(() => starts.Count == 4, "Missing first terminal for slow start");
            Press(Key.M, PhysicalKey.M, RawInputModifiers.Control | RawInputModifiers.Shift);
            Check(window.ShowingFiles, "return to Files during a slow launch");
            resume.SetResult();
            SubstituteSessionHost.WaitUntil(() => !view.Busy, "Slow launch did not finish");
            Check(starts.Count == 4 && window.ShowingFiles, "leaving the new screen prevents the second start");
            Directory.Delete(root, true);
            Console.WriteLine("PASS Files terminal menu, session prompt, cancelled launch, paired folders, single split and interrupted launch");

            void WaitForFiles() => SubstituteSessionHost.WaitUntil(() => window.ShowingFiles && !view.Busy, "Files not ready");

            void Choose(string query)
            {
                Press(Key.P, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
                var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
                palette.GetVisualDescendants().OfType<TextBox>().Single().Text = query;
                VisualConsistencyChecks.Flush(window);
                Press(Key.Enter, PhysicalKey.Enter);
                Check(dialog.IsOpen, "confirmation for " + query);
            }

            void Accept() => dialog.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        catch
        {
            Console.Error.WriteLine("Files launch check data kept in " + root);
            throw;
        }
        finally
        {
            resume.TrySetResult();
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            SubstituteSessionHost.WaitUntil(() => closed, "The Files launch window did not close");
        }

        void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            window.KeyPress(key, modifiers, physical, "");
            window.KeyRelease(key, modifiers, physical, "");
            VisualConsistencyChecks.Flush(window);
        }

        void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException($"Files launch failed for {label}. Starts: {string.Join(", ", starts)}");
        }
    }

    private static void CheckAccountChoice(TerminalWindow window, string root, string child, Action<string> choose)
    {
        if (!AgentProfileLocation.Resolve().StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The Files test needs an isolated agent store.");
        var store = AgentProfileStore.OpenDefault();
        var work = store.Attach("Work", "claude", LocalFiles.CreateFolder(root, "work"));
        var personal = store.Attach("Personal", "codex", LocalFiles.CreateFolder(root, "personal"));
        var dialog = AlDialogHost.For(window);
        try
        {
            SubstituteSessionHost.Wait(AgentAccounts.Shared.ReloadAsync());
            choose("Start agent here");
            var accounts = dialog.GetVisualDescendants().OfType<ComboBox>().Single(box => box.Name == "FilesAgentAccount");
            var start = dialog.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "FilesStartAgent");
            if (accounts.ItemCount != 2 || start.IsEnabled ||
                !dialog.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == child))
                throw new InvalidOperationException("The agent prompt must show the folder and wait for an account.");
            accounts.SelectedIndex = 1;
            if (!start.IsEnabled) throw new InvalidOperationException("Choosing an agent must enable Start.");
        }
        finally
        {
            dialog.Cancel();
            store.Remove(personal);
            store.Remove(work);
            SubstituteSessionHost.Wait(AgentAccounts.Shared.ReloadAsync());
        }
    }
}
