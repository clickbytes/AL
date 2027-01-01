using System.Diagnostics;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

// Task review opens on a repository that has far more untracked files than it lists.
internal static class LargeReviewViewChecks
{
    internal static void Run()
    {
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var git = Path.Combine(programs, "Git", "cmd", "git.exe");
        if (!File.Exists(git)) { Console.WriteLine("SKIPPED large review view. Git for Windows unavailable."); return; }
        var root = Directory.CreateTempSubdirectory("al-review-ui-").FullName;
        var window = new TerminalWindow(diagnostic: true) { Width = 1040, Height = 680 };
        try
        {
            using (var init = Process.Start(new ProcessStartInfo(git, ["init", "--template=", "-q", "-b", "trial"])
                { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true })!)
                init.WaitForExit();
            for (var i = 0; i < 10_000; i++) File.WriteAllText(Path.Combine(root, $"untracked-{i:00000}.txt"), "new");
            window.Show();
            var tasks = new ReviewTasks();
            tasks.Current.Connect(root);
            var dialog = new TaskReviewDialog(window.Dialogs, tasks,
                () => Task.FromResult(Array.Empty<ReviewItem>()), () => true);
            var clock = Stopwatch.StartNew();
            var shown = dialog.ShowAsync(ReviewPage.Changes, "");
            var host = AlDialogHost.For(window);
            // The host also holds the window behind the dialog.
            IEnumerable<T> Shown<T>() => host.Surface?.GetVisualDescendants().OfType<T>() ?? [];
            ListBox? List() => Shown<ListBox>().SingleOrDefault(b => b.Name == "ReviewItems");
            Wait(() => List()?.ItemCount == ReviewGit.ShownChanges, "the list");
            var opened = clock.ElapsedMilliseconds;
            var notice = Shown<TextBlock>().Single(t => t.Name == "ReviewNotice");
            Check(notice.Text == $"{8000:N0} more changes are not listed. The first {2000:N0} are shown.",
                "a line says how many were left out");
            Check(Shown<Button>().Any(b => Equals(b.Content, $"Changes  {10000:N0}")),
                "all changes are counted");
            Shown<Button>().Single(b => Equals(b.Content, "Close"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(() => shown.IsCompleted, "close");
            Directory.Delete(root, true);
            Console.WriteLine($"PASS task review opens with 10,000 untracked files in {opened} ms");
        }
        catch
        {
            Console.Error.WriteLine("Large review view data kept in " + root);
            throw;
        }
        finally { window.Close(); }

        void Wait(Func<bool> done, string operation)
        {
            var elapsed = Stopwatch.StartNew();
            while (!done())
            {
                Check(elapsed.Elapsed < TimeSpan.FromSeconds(30), "timeout during " + operation);
                VisualConsistencyChecks.Flush(window);
                Thread.Sleep(5);
            }
            VisualConsistencyChecks.Flush(window);
        }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Large review view check failed for " + label);
    }
}
