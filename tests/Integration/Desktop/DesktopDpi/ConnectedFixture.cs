using System.Reflection;
using System.Runtime.CompilerServices;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;

/// <summary>A window that looks connected to a session host, without a host: attached terminals, a split pane and a
/// stand-in connection that no check calls.</summary>
internal static class ConnectedFixture
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>What a pane that a check builds says about agents.</summary>
    internal static PaneAgents Agents => PaneAgents.Of(AppServices.Current);

    /// <summary>Attaches the terminal as after a real attach: a frame of its epoch makes this the settled writer.</summary>
    internal static void SetCurrent(SessionController controller, SessionInfo? session, TerminalFrame? frame = null)
    {
        var attachment = typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
        attachment.GetType().GetProperty("Current", Members)!.SetValue(attachment, session);
        if (session is null) return;
        attachment.GetType().GetProperty("Frame", Members)!.SetValue(attachment,
            frame ?? new TerminalFrame(0, 80, 24, 0, 0, true, false, false, [], []));
        attachment.GetType().GetField("frameEpoch", Members)!.SetValue(attachment, session.Epoch);
    }

    /// <summary>Shows the first terminal and, to its right, a second pane with the other one.</summary>
    internal static Pane ShowSplit(TerminalWindow window, SessionInfo first, SessionInfo second,
        TerminalFrame? secondFrame = null)
    {
        var state = (WindowPaneState)typeof(TerminalWindow).GetField("paneState", Members)!.GetValue(window)!;
        var screen = state.DisplayedScreen ?? throw new InvalidOperationException("No screen.");
        var primary = new WorkspacePane(screen, first.Id);
        var other = new WorkspacePane(Guid.NewGuid(), second.Id);
        if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, primary, other),
                primary.PaneId, out var layout))
            throw new InvalidOperationException("Invalid split fixture.");
        var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", Members)!.CreateDelegate<Action<Guid>>(window);
        var split = new Pane(other, activate, TerminalTheme.Carbon, window.InputScopes, Agents);
        typeof(TerminalWindow).GetMethod("ConfigurePaneMenu", Members)!.Invoke(window, [other, split]);
        state.Views.Add(other.PaneId, split);
        SetCurrent(split.Controller, second, secondFrame);
        typeof(TerminalWindow).GetMethod("ShowPaneLayout", Members)!.Invoke(window, [layout]);
        return split;
    }

    /// <summary>
    /// Tells the views that the controller changed, which a stand-in attachment does not do by itself. The message
    /// replaces "Connecting to session host…", a state that would never settle.
    /// </summary>
    internal static void Changed(SessionController controller, string message = "") =>
        typeof(SessionController).GetMethod("SetMessage", Members)!.Invoke(controller, [message]);

    /// <summary>
    /// Keeps the window from sending its size to a stand-in connection. A slow run outlasts the delay of the resize
    /// timer, and the call would then reach a client that cannot answer.
    /// </summary>
    internal static void StopResizing(TerminalWindow window) =>
        ((IDisposable)typeof(TerminalWindow).GetField("resize", Members)!.GetValue(window)!).Dispose();

    /// <summary>A connection that no call may reach.</summary>
    internal static Connection Uncalled() => new((AL.Session.Client.SessionClient)
        RuntimeHelpers.GetUninitializedObject(typeof(AL.Session.Client.SessionClient)));

    /// <summary>
    /// Makes the controller report a connected host that offers these shells. Dispose the result to take the host
    /// away again.
    /// </summary>
    internal static IDisposable Connect(SessionController controller, Connection connection, params string[] shells)
    {
        var host = typeof(SessionController).GetField("host", Members)!.GetValue(controller)!;
        var current = host.GetType().GetProperty("Current", Members)!;
        var offered = typeof(SessionController).GetProperty("Shells")!;
        current.SetValue(host, connection);
        offered.SetValue(controller, shells);
        return new Disconnect(() =>
        {
            current.SetValue(host, null);
            offered.SetValue(controller, Array.Empty<string>());
        });
    }

    private sealed class Disconnect(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
