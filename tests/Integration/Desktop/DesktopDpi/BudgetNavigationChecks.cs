using System.Reflection;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class BudgetNavigationChecks
{
    internal static void Run(Window source, Action<Window, double> scale)
    {
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        var instance = Guid.NewGuid();
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance.ToString("D"));
        Window? manager = null;
        try
        {
            var path = Path.Combine(Path.GetTempPath(), "AL-workspace-tests", instance.ToString("N"), "workspaces.db");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var store = new WorkspaceBudgetStore(path);
            var projects = new WorkspaceProjectStore(path);
            var demo = projects.Create("Demo").Id;
            for (var i = 0; i < 100; i++)
            {
                var session = Guid.NewGuid();
                store.Save(session, WorkspaceBudget.Empty, i % 2 == 0 ? "Duplicate" : new string('A', 80));
                if (i < 12) projects.Assign(session, demo);
            }

            var open = source.GetType().GetMethod("OpenBudgetsAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            ((Task)open.Invoke(source, null)!).GetAwaiter().GetResult();
            manager = source.OwnedWindows.Single(w => w.Title == "Projects & budgets");
            T Find<T>(string name) where T : Control =>
                manager.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            Button[] Rows() => manager.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Name?.StartsWith("BudgetSession_") == true).ToArray();
            void Until(Func<bool> ready)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                do
                {
                    Dispatcher.UIThread.RunJobs();
                    if (ready()) return;
                    Thread.Sleep(10);
                } while (timer.Elapsed < TimeSpan.FromSeconds(8));
                throw new TimeoutException($"Budget tree has {Rows().Length} visible sessions");
            }
            Until(() => Rows().Length == 100 && Find<Button>("SaveBudgets").IsEnabled);
            if (Rows().Select(r => r.Name).Distinct().Count() != 100 ||
                Find<Button>("ResumeBudgetSession").IsEnabled || Find<Button>("ApplyBudgets").IsEnabled)
                throw new InvalidOperationException("Duplicate session identity or unavailable layout actions");
            var search = Find<TextBox>("BudgetSearch");
            search.Text = "demo";
            Until(() => Rows().Length == 12);
            search.Text = "No matching project";
            Until(() => Rows().Length == 0);
            search.Text = "";
            Until(() => Rows().Length == 100);
            foreach (var (width, height) in new[] { (720, 480), (1280, 720) })
            foreach (var factor in new[] { 1d, 1.5d })
            {
                manager.Width = width;
                manager.Height = height;
                scale(manager, factor);
                manager.UpdateLayout();
                foreach (var button in new[] { "SaveBudgets", "RefreshBudgets", "ResumeBudgetSession", "ApplyBudgets" })
                {
                    var control = Find<Button>(button);
                    var p = Avalonia.VisualExtensions.TranslatePoint(control, default, manager);
                    if (p is null || p.Value.X < 0 || p.Value.Y < 0 || p.Value.X + control.Bounds.Width > width + 1 ||
                        p.Value.Y + control.Bounds.Height > height + 1)
                        throw new InvalidOperationException($"{button} outside {width}x{height} at {factor}");
                }
            }
            Console.WriteLine("PASS 100 saved sessions, duplicate names, project search, empty filter and budget actions at 100/150%");
            manager.Close();
            RunData.Remove();
        }
        finally
        {
            manager?.Close();
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous);
        }
    }
}
