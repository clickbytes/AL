using System.ComponentModel;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Lists the local TCP listeners with their processes, and what a person can do about each.</summary>
/// <param name="host">Knows the running terminals.</param>
/// <param name="read">Finds the listeners and their terminals. Null for those of this computer.</param>
internal sealed class PortExplorer(IToolPicker picker, INotices notices, IActivity activity, IActivePane active,
    INavigator navigator, SessionController host, Func<HashSet<int>, PortOwner[]>? read = null) : IDisposable
{
    private readonly Func<HashSet<int>, PortOwner[]> read = read ?? PortOwner.Read;
    private PortWatch? watch;

    internal PortWatch Watch => watch ??= new(notices, LocalListeners.Read, port => ShowAsync(port));

    private bool enabled = true;
    private int revision;

    internal void SetEnabled(bool value)
    {
        if (enabled == value) return;
        enabled = value;
        revision++;
        if (!value) watch?.Stop();
    }

    public void Dispose()
    {
        enabled = false;
        revision++;
        watch?.Dispose();
    }

    /// <param name="filter">Shows this port first, and offers to wait for it when nothing listens there.</param>
    internal async Task ShowAsync(int? filter = null)
    {
        if (!enabled) return;
        var target = active.Capture();
        var version = revision;
        bool current() => version == revision && target();
        var terminals = host.Sessions.Where(session => !session.Exited).DistinctBy(session => session.ProcessId)
            .ToDictionary(session => session.ProcessId);
        var owners = await ReadAsync(terminals.Keys.ToHashSet(), current);
        if (owners is null) return;
        await picker.ShowAsync("Port Explorer · Local TCP", Choices(owners, terminals, filter, current),
            current, "Port, address, process, PID…", filter?.ToString());
    }

    private async Task<PortOwner[]?> ReadAsync(HashSet<int> ids, Func<bool> current)
    {
        try
        {
            using var reading = activity.Begin("Reading local ports…");
            var owners = await Task.Run(() => read(ids));
            return current() ? owners : null;
        }
        catch (Exception failure) when (failure is Win32Exception or IOException)
        {
            if (current()) notices.Refuse(failure.Message);
            return null;
        }
    }

    private List<ToolChoice> Choices(PortOwner[] owners, Dictionary<int, SessionInfo> terminals, int? filter,
        Func<bool> current)
    {
        List<ToolChoice> choices = [];
        if (Watch.Port is { } watched)
            choices.Add(new($"Stop watching port {watched}", "Cancel this window's port watch", () => Done(Watch.Stop)));
        if (filter is { } port && owners.All(owner => owner.Listener.Port != port))
            choices.Add(new($"Watch port {port}", "No listener. Notify when the port opens.",
                () => Done(() => Watch.Start(port, null))));
        foreach (var owner in owners)
            choices.Add(Row(owner, owner.Terminal is { } id ? terminals[id] : null, current));
        choices.Add(new("Refresh", "Read the local TCP listener tables again.", () => ShowAsync(filter)));
        return choices;
    }

    private ToolChoice Row(PortOwner owner, SessionInfo? terminal, Func<bool> current)
    {
        var row = owner.Listener;
        var place = terminal is null ? null : $"{WorkspaceStyle.ProfileLabel(terminal.Shell)} PID {terminal.ProcessId}";
        var detail = $"{row.Endpoint} · TCP listening{(place is null ? "" : $" · {place}")}";
        return new($"{row.Port,5}    {owner.Process,-20}   PID {row.Pid,-7}   {row.Address}", detail, () =>
            picker.ShowAsync(row.Endpoint, [.. Actions(owner, terminal, place, detail, current)], current));
    }

    private IEnumerable<ToolChoice> Actions(PortOwner owner, SessionInfo? terminal, string? place, string detail,
        Func<bool> current)
    {
        var row = owner.Listener;
        if (row.BrowserUrl is { } url)
            yield return new("Open in browser", url,
                () => active.Terminal.OpenLinkAsync(new LinkHit(url, url, default, false)));
        if (terminal is not null)
            yield return new("Go to terminal", $" · {place}", () => GoToAsync(terminal, row, current));
        yield return new("Process details", detail, () => picker.InspectAsync(owner.Process,
            $"Process    {owner.Process}\nPID        {row.Pid}\nTCP        {row.Endpoint}\nState      Listening\n" +
            $"Terminal   {place ?? "Unknown"}"));
        yield return new("Copy endpoint", row.Endpoint, () => active.Terminal.CopyAsync(row.Endpoint));
        yield return new("Watch port", "Notify when this listener closes or changes owner.",
            () => Done(() => Watch.Start(row.Port, row)));
    }

    // The process can have ended, and Windows can have given its ID to another one.
    private async Task GoToAsync(SessionInfo terminal, LocalListener listener, Func<bool> current)
    {
        if (!current()) return;
        bool SameTerminal() => host.Sessions.Any(session => session.Id == terminal.Id && !session.Exited &&
            session.ProcessId == terminal.ProcessId && session.StartedUtcTicks == terminal.StartedUtcTicks);
        if (!SameTerminal()) { notices.Refuse(CommandAvailability.Outdated); return; }

        // A server can restart or change owner without the original terminal ending.
        var owners = await ReadAsync(host.Sessions.Where(s => !s.Exited).Select(s => s.ProcessId).ToHashSet(), current);
        if (owners is null) return;
        if (!SameTerminal() || !owners.Any(row => row.Listener == listener && row.Terminal == terminal.ProcessId))
        {
            notices.Refuse(CommandAvailability.Outdated);
            return;
        }
        await navigator.ShowTerminalAsync(terminal.Id);
    }

    private static Task Done(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}
