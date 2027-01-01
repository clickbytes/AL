using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.VisualTree;

/// <summary>A window restores a saved dock that names a tool which it does not have.</summary>
internal static class DockRestoreChecks
{
    internal static void Run()
    {
        var window = new TerminalWindow(true) { Width = 1080, Height = 670 };
        try
        {
            window.Show();
            ConnectedFixture.StopResizing(window);
            var session = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            ConnectedFixture.SetCurrent(window.Controller, session);
            window.RefreshInventory([session], session, connected: true);
            VisualConsistencyChecks.Flush(window);
            var dock = window.GetVisualDescendants().OfType<WorkspaceToolDock>().Single();
            // The layout names a tool of another AL and does not name Details.
            dock.Restore(new(345, true, true, 62, new("git.history", ["git.history", "assistant"]),
                new("files", ["files", "problems", "sessions", "watch"]), LowerActive: true));
            VisualConsistencyChecks.Flush(window);
            var saved = window.CaptureMainWindow()?.Dock;
            if (saved is not { SplitPercent: 62, LowerActive: true, Upper.Selected: "assistant", Lower.Selected: "files" } ||
                !saved.Upper.Tabs.SequenceEqual(["assistant", "details"]) ||
                !saved.Lower.Tabs.SequenceEqual(["files", "problems", "sessions", "watch"]))
                throw new InvalidOperationException("A dock with an unknown tool did not keep the rest of its layout.");
            Console.WriteLine("PASS right dock restore with an unknown and a missing tool");
        }
        finally { window.Close(); }
    }
}
