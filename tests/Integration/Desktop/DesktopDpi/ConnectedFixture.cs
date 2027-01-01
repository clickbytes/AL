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
    internal static PaneAgents Agents => PaneAgents.Of(TestApplication.Services);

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

    /// <summary>
    /// Shows a new screen with one pane for the terminal, as a window connected to a session host does, and lists the
    /// terminal. Returns the pane.
    /// </summary>
    /// <param name="listed">What the host lists. Without it the terminal joins what it lists already.</param>
    internal static Pane ShowScreen(TerminalWindow window, SessionInfo session, SessionInfo[]? listed = null,
        TerminalFrame? frame = null, Action<Pane>? joins = null)
    {
        SessionInfo[] sessions = listed ??
            [.. window.Controller.Sessions.Where(known => known.Id != session.Id), session];
        window.Controller.Sessions = sessions;
        var pane = OpenScreen(window, session.Id, view =>
        {
            joins?.Invoke(view);
            SetCurrent(view.Controller, session, frame);
        });
        Changed(pane.Controller);
        window.RefreshInventory(sessions, connected: true);
        return pane;
    }

    /// <summary>Shows a new screen with one pane that has no terminal, for a check that only needs a terminal view.</summary>
    internal static Pane ShowEmptyScreen(TerminalWindow window) => OpenScreen(window, null, _ => { });

    private static Pane OpenScreen(TerminalWindow window, Guid? session, Action<Pane> attach)
    {
        var state = State(window);
        var leaf = new WorkspacePane(Guid.NewGuid(), session);
        if (!WorkspaceLayout.TryRestore(leaf, leaf.PaneId, out var layout))
            throw new InvalidOperationException("Invalid screen fixture.");
        var pane = (Pane)Call(window, "PreparePane", leaf, Guid.Empty)!;
        // A stand-in has no host to take its size. A slow run outlasts the delay of the resize timer, and the window
        // would then report a host that is unavailable.
        ((IDisposable)typeof(Pane).GetField("resize", Members)!.GetValue(pane)!).Dispose();
        attach(pane);
        Call(window, "ConfigurePaneMenu", leaf, pane);
        var screen = Guid.NewGuid();
        state.Views.Add(leaf.PaneId, pane);
        state.Layouts.Add(screen, layout);
        ((WorkspaceTabs)typeof(TerminalWindow).GetProperty("tabs", Members)!.GetValue(window)!).Add(screen);
        Call(window, "ShowOpenedScreen", screen, pane);
        return pane;
    }

    /// <summary>The connection of the active pane, or of the window while no pane is active.</summary>
    internal static SessionController Active(TerminalWindow window) =>
        (SessionController)typeof(TerminalWindow).GetProperty("ActiveController", Members)!.GetValue(window)!;

    /// <summary>
    /// Selects the terminal of a substitute host as Explorer does, takes the right to write when it is free and waits
    /// for its screen. Returns the connection that shows it.
    /// </summary>
    internal static SessionController Select(TerminalWindow window, Guid session)
    {
        SubstituteSessionHost.Wait(window.Controller.RefreshListAsync());
        // A refresh is skipped while the window talks to the host, and a selection is ignored then.
        SubstituteSessionHost.WaitUntil(() => !window.Controller.Busy &&
            window.Controller.Sessions.Any(listed => listed.Id == session), "The terminal was not listed.");
        SubstituteSessionHost.Wait((Task)Call(window, "SelectAsync", (Guid?)session)!);
        SubstituteSessionHost.WaitUntil(() => Active(window).Current?.Id == session && Active(window).Frame is not null,
            "The terminal has no screen content.");
        var shown = Active(window);
        SubstituteSessionHost.Wait(shown.ClaimIfFreeAsync());
        return shown;
    }

    /// <summary>Shows to the right of the shown pane a second pane with the other terminal, and returns it.</summary>
    internal static Pane ShowSplit(TerminalWindow window, SessionInfo first, SessionInfo second,
        TerminalFrame? secondFrame = null)
    {
        var state = State(window);
        var screen = state.DisplayedScreen ?? throw new InvalidOperationException("No screen.");
        var primary = state.Layouts[screen].Panes.Single();
        if (primary.SessionId != first.Id) throw new InvalidOperationException("The screen shows another terminal.");
        var other = new WorkspacePane(Guid.NewGuid(), second.Id);
        if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, primary, other),
                primary.PaneId, out var layout))
            throw new InvalidOperationException("Invalid split fixture.");
        var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", Members)!.CreateDelegate<Action<Guid>>(window);
        var split = new Pane(other, activate, TerminalTheme.Carbon, window.InputScopes, Agents);
        Call(window, "ConfigurePaneMenu", other, split);
        state.Views.Add(other.PaneId, split);
        SetCurrent(split.Controller, second, secondFrame);
        Call(window, "ShowPaneLayout", layout);
        return split;
    }

    /// <summary>
    /// Tells the views that the controller changed, which a stand-in attachment does not do by itself. The message
    /// replaces "Connecting to session host…", a state that would never settle.
    /// </summary>
    internal static void Changed(SessionController controller, string message = "") =>
        typeof(SessionController).GetMethod("SetMessage", Members)!.Invoke(controller, [message]);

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

    internal static WindowPaneState State(TerminalWindow window) =>
        (WindowPaneState)typeof(TerminalWindow).GetField("paneState", Members)!.GetValue(window)!;

    private static object? Call(TerminalWindow window, string method, params object?[] arguments) =>
        typeof(TerminalWindow).GetMethod(method, Members)!.Invoke(window, arguments);

    private sealed class Disconnect(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
