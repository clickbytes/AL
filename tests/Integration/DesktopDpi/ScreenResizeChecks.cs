using System.Linq.Expressions;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class ScreenResizeChecks
{
    internal static void Run(Assembly desktop)
    {
        var workspaces = Assembly.Load("AL.Workspaces");
        var layoutType = workspaces.GetType("AL.Workspaces.WorkspaceScreenLayout", true)!;
        var leafType = workspaces.GetType("AL.Workspaces.WorkspaceScreenLeaf", true)!;
        var splitType = workspaces.GetType("AL.Workspaces.WorkspaceScreenSplit", true)!;
        var axisType = workspaces.GetType("AL.Workspaces.WorkspaceSplitAxis", true)!;
        object Leaf() => Activator.CreateInstance(leafType, Guid.NewGuid())!;
        object Split(string axis, int percent, object first, object second) =>
            Activator.CreateInstance(splitType, Enum.Parse(axisType, axis), percent, first, second)!;
        object original = Split("Horizontal", 60,
            Split("Vertical", 40, Leaf(), Leaf()), Leaf());

        object? committed = null;
        var receiver = new CommitReceiver(value => committed = value);
        var argument = Expression.Parameter(layoutType, "layout");
        var commit = Expression.Lambda(typeof(Action<>).MakeGenericType(layoutType),
            Expression.Call(Expression.Constant(receiver), typeof(CommitReceiver).GetMethod(nameof(CommitReceiver.Commit))!,
                Expression.Convert(argument, typeof(object))), argument).Compile();
        Func<Guid, Control> resolve = _ => new Border { Background = Brushes.DarkSlateGray, MinWidth = 80, MinHeight = 60 };
        var viewType = desktop.GetType("AL.Desktop.ScreenLayoutView", true)!;
        var view = (Control)Activator.CreateInstance(viewType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, [resolve, commit], null)!;
        var show = viewType.GetMethod("ShowLayout")!;
        show.Invoke(view, [original]);
        var window = new Window { Width = 900, Height = 600, Content = view };
        window.Show();
        Flush();

        var splitters = window.GetVisualDescendants().OfType<GridSplitter>().ToArray();
        Require(splitters.Length == 2, "nested screen splitter count");
        var nested = splitters.Single(splitter => splitter.ResizeDirection == GridResizeDirection.Rows);
        nested.Focus();
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, "");
        window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, "");
        Flush();
        Require(committed is not null, "nested ratio commit");
        var nestedRatio = (int)splitType.GetProperty("FirstPercent")!.GetValue(splitType.GetProperty("First")!.GetValue(committed))!;
        Require(nestedRatio != 40 && (int)splitType.GetProperty("FirstPercent")!.GetValue(committed)! == 60,
            "nested resize preserves outer ratio");

        show.Invoke(view, [committed]);
        committed = null;
        var outer = window.GetVisualDescendants().OfType<GridSplitter>()
            .Single(splitter => splitter.ResizeDirection == GridResizeDirection.Columns);
        outer.Focus();
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, "");
        window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, "");
        Flush();
        Require(committed is not null &&
            (int)splitType.GetProperty("FirstPercent")!.GetValue(committed)! != 60,
            "outer ratio commit after nested resize");
        window.Close();
        Console.WriteLine("PASS nested screen keyboard resize preserves and commits both ratios");
    }

    private static void Flush()
    {
        Dispatcher.UIThread.RunJobs();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class CommitReceiver(Action<object> accept)
    {
        public void Commit(object value) => accept(value);
    }
}
