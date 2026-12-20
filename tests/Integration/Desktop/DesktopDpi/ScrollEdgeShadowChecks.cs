using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class ScrollEdgeShadowChecks
{
    internal static void Run()
    {
        var tall = new ScrollViewer { Content = Rows(40), Height = 100, Width = 200 };
        var shadows = new ScrollEdgeShadows(tall);
        var window = new Window { Width = 240, Height = 160, Content = shadows };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        shadows.Refresh();
        Check(!shadows.TopVisible && shadows.BottomVisible, "at the top only the bottom edge may shadow");

        tall.Offset = new Vector(0, 50);
        Dispatcher.UIThread.RunJobs();
        shadows.Refresh();
        Check(shadows.TopVisible && shadows.BottomVisible, "in the middle both edges may shadow");

        tall.Offset = new Vector(0, tall.Extent.Height);
        Dispatcher.UIThread.RunJobs();
        shadows.Refresh();
        Check(shadows.TopVisible && !shadows.BottomVisible, "at the end only the top edge may shadow");

        var list = new ListBox { Height = 100, Width = 200 };
        for (var i = 0; i < 40; i++) list.Items.Add(new ListBoxItem { Content = "Row " + i });
        var listShadows = new ScrollEdgeShadows(list);
        window.Content = listShadows;
        Dispatcher.UIThread.RunJobs();
        listShadows.Refresh();
        Check(!listShadows.TopVisible && listShadows.BottomVisible, "a long ListBox must show the bottom edge");

        var shortList = new ScrollEdgeShadows(new ScrollViewer { Content = Rows(2), Height = 100, Width = 200 });
        window.Content = shortList;
        Dispatcher.UIThread.RunJobs();
        shortList.Refresh();
        Check(!shortList.TopVisible && !shortList.BottomVisible, "content that fits must not show an edge");
        window.Close();
        Console.WriteLine("PASS scroll edge shadows at top, middle, end, ListBox and short content");
    }

    private static StackPanel Rows(int count)
    {
        var panel = new StackPanel();
        for (var i = 0; i < count; i++) panel.Children.Add(new TextBlock { Text = "Row " + i, Height = 20 });
        return panel;
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("Scroll edge shadows: " + message + ".");
    }
}
