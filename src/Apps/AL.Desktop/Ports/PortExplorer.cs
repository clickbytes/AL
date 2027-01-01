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

    public void Dispose() => watch?.Dispose();

    /// <param name="filter">Shows this port first, and offers to wait for it when nothing listens there.</param>
    internal async Task ShowAsync(int? filter = null)
    {
        if (!enabled) return;
        var target = active.Capture();
        var version = revision;
        bool current() => version == revision && target();
        var terminals = host.Sessions.Where(session => !session.Exited).DistinctBy(session => session.ProcessId)
            .ToDictionary(session => session.ProcessId);
        PortOwner[] owners;
        try
        {
            using var reading = activity.Begin("Reading local ports…");
            var ids = terminals.Keys.ToHashSet();
            owners = await Task.Run(() => read(ids));
        }
        catch (Exception failure) when (failure is Win32Exception or IOException)
        {
            notices.Refuse(failure.Message);
            return;
        }
        if (!current()) return;
        await picker.ShowAsync("Port Explorer · Local TCP", Choices(owners, terminals, filter, current),
            current, "Port, address, process, PID…", filter?.ToString());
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
            picker.ShowAsync(row.Endpoint, [.. Actions(owner, terminal, place, detail)], current));
    }

    private IEnumerable<ToolChoice> Actions(PortOwner owner, SessionInfo? terminal, string? place, string detail)
    {
        var row = owner.Listener;
        if (row.BrowserUrl is { } url)
            yield return new("Open in browser", url,
                () => active.Terminal.OpenLinkAsync(new LinkHit(url, url, default, false)));
        if (terminal is not null)
            yield return new("Go to terminal", $" · {place}", () => GoToAsync(terminal));
        yield return new("Process details", detail, () => picker.InspectAsync(owner.Process,
            $"Process    {owner.Process}\nPID        {row.Pid}\nTCP        {row.Endpoint}\nState      Listening\n" +
            $"Terminal   {place ?? "Unknown"}"));
        yield return new("Copy endpoint", row.Endpoint, () => active.Terminal.CopyAsync(row.Endpoint));
        yield return new("Watch port", "Notify when this listener closes or changes owner.",
            () => Done(() => Watch.Start(row.Port, row)));
    }

    // The process can have ended, and Windows can have given its ID to another one.
    private Task GoToAsync(SessionInfo terminal)
    {
        if (host.Sessions.Any(session => session.Id == terminal.Id && !session.Exited &&
            session.StartedUtcTicks == terminal.StartedUtcTicks)) return navigator.ShowTerminalAsync(terminal.Id);
        notices.Refuse(CommandAvailability.Outdated);
        return Task.CompletedTask;
    }

    private static Task Done(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}
