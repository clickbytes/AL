using AL.Discovery;
using AL.Extensions;
using AL.Session.Contracts;
using Avalonia;

namespace AL.Desktop;

/// <summary>What a new pane starts, and what happens to it when no pane can show it.</summary>
/// <param name="Create">
/// Creates the terminal on the given connection, and returns null when nothing started. The function says whether the
/// pane is still wanted.
/// </param>
/// <param name="Unplaced">Said when the terminal started and no pane shows it.</param>
/// <param name="ClosesUnplaced">Ends a terminal without a pane. Otherwise it stays in Overview.</param>
internal sealed record PaneStart(Func<SessionController, Func<bool>, Task<SessionInfo?>> Create, string Unplaced,
    bool ClosesUnplaced = false)
{
    /// <summary>What a screen says about a terminal that it could not show.</summary>
    internal const string NoScreen = "The terminal started, but no screen could show it. Open it from Explorer.";

    /// <summary>The size of a terminal that starts before anything shows how large its pane will be.</summary>
    internal static (int Columns, int Rows) SmallGrid => (80, 24);

    /// <summary>The size of the pane that shows now, for a program that starts before its own is laid out.</summary>
    internal static (int Columns, int Rows) GridOf(TerminalView shown) =>
        shown.Bounds is { Width: > 0, Height: > 0 } ? shown.GridSize : SmallGrid;

    /// <summary>
    /// The size that one pane in an area gives its terminal, for a screen that opens while no pane shows. A program then
    /// sees no change of size right after its start.
    /// </summary>
    internal static (int Columns, int Rows) GridOfOnlyPane(Size area, TerminalView measure, SettingsPresenter settings)
    {
        // The border of the pane, its header and the footer of a running terminal take the rest.
        var footer = settings.HiddenFooter == FooterItems.All ? 0 : PaneFooter.BarHeight;
        var terminal = new Size(area.Width - 2, area.Height - 2 - WorkspaceStyle.BarHeight - footer);
        if (terminal is not { Width: > 0, Height: > 0 }) return SmallGrid;
        measure.TerminalFontSize = settings.TerminalFontSize;
        return measure.GridFor(terminal);
    }

    /// <summary>A terminal that runs already, for a screen of its own.</summary>
    internal static PaneStart Existing(SessionInfo running) =>
        new((_, _) => Task.FromResult<SessionInfo?>(running), NoScreen);

    internal static PaneStart Shell(string shell, string? domain, ShellStarter starter, string? folder = null,
        (int Columns, int Rows)? grid = null) => new(
        (creator, wanted) => starter.StartAsync(creator, new(shell, folder, domain), grid ?? SmallGrid,
            stillWanted: wanted),
        "Could not split. The new terminal is available in Explorer.");

    internal static PaneStart Ssh(SshDestination destination, string? domain,
        (int Columns, int Rows)? grid = null) => new(
        (creator, _) => creator.CreateSshAsync(destination, grid ?? SmallGrid, domain),
        "Could not show the new SSH pane. The new terminal was closed.", ClosesUnplaced: true);

    internal static PaneStart Agent(Guid account, AgentSessionProfiles profiles,
        Func<SessionController, (int, int), Task<SessionInfo?>> create,
        (int Columns, int Rows)? grid = null) => new(async (creator, _) =>
        {
            // Remembered before the host reports it, so a layout saved now already names the account.
            if (await create(creator, grid ?? SmallGrid) is not { } started) return null;
            profiles.Remember(started.Id, account);
            return started;
        }, "The agent started, but no pane could show it. Open it from Explorer.");

    internal static PaneStart Program(CliApproval approval, string[] arguments, string folder, string? domain,
        (int Columns, int Rows) grid) => new(
        (creator, _) => creator.CreateCliAsync(approval, arguments, folder, grid, domain),
        NoScreen);

    internal static PaneStart Provider(ExtensionPackage package, string provider, IReadOnlySet<string> permissions,
        string? domain, (int Columns, int Rows) grid) => new(
        (creator, _) => creator.CreateExtensionSessionAsync(package, provider, permissions, grid, domain),
        NoScreen);
}
