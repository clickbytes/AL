using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Threading;

// A pane window of its own beside the terminal window.
internal sealed partial class TourStage
{
    internal void PaneWindow()
    {
        SessionInfo[] sessions =
        [
            new(new Guid(6, 0, 0, new byte[8]), "pwsh", 10006, 1, 1, true, false),
            new(new Guid(7, 0, 0, new byte[8]), "powershell", 10007, 1, 1, true, false)
        ];
        var host = new SubstituteSessionHost
        {
            Shells = ["powershell", "pwsh", "cmd"],
            Answers = async (request, reply) =>
            {
                var session = sessions.FirstOrDefault(item => item.Id == request.Session);
                if (request.Op == "list") return reply with { Sessions = sessions };
                if (session is null) return null;
                if (request.Op == "read") await Task.Delay(50);
                return request.Op switch
                {
                    "attach" or "claim" => reply with { Info = session },
                    "read" => reply with
                    {
                        Info = session, Signals = TerminalSignals.None,
                        Frame = TourScene.Text($"PS C:\\code\\website> {(session.Shell == "pwsh" ? "git status" : "dir")}")
                    },
                    "resize" => reply,
                    _ => null
                };
            }
        };
        var window = new PaneWorkspaceWindow(null, TerminalTheme.Carbon) { ClosesAsLastWindow = () => false };
        scene.Show(window, host);
        var directory = (SessionController)TourScene.Member(window, "directory")!;
        host.Serve(directory);
        window.Show();
        TourCapture.Until(window, () => (bool)TourScene.Member(window, "snapshotsReady")!, "The pane window did not open.");
        var leaves = sessions.Select(session => new WorkspacePane(Guid.NewGuid(), session.Id)).ToArray();
        if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, leaves[0],
                leaves[1]), leaves[0].PaneId, out var layout))
            throw new InvalidOperationException("Invalid pane window fixture.");
        var views = (Dictionary<Guid, WorkspacePaneView>)TourScene.Member(window, "panes")!;
        views.Clear();
        TourScene.Set(window, "layout", layout);
        TourScene.Invoke(window, "RefreshLayout");
        foreach (var leaf in leaves)
        {
            var view = views[leaf.PaneId];
            host.Serve(view.Controller);
            SubstituteSessionHost.Wait(view.Controller.StartAsync());
            SubstituteSessionHost.Wait(view.Controller.AttachAsync(leaf.SessionId!.Value));
        }
        SubstituteSessionHost.Wait(directory.RefreshListAsync());
        TourCapture.Until(window, () => views.Values.All(view => view.Terminal.IsEffectivelyVisible),
            "A pane shows no terminal.");
        Dispatcher.UIThread.RunJobs();
    }
}
