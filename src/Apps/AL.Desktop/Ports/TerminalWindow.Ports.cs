using System.ComponentModel;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private CancellationTokenSource? listenerWatch;
    private int watchedPort;

    private async Task ShowPortsAsync(int? filter = null)
    {
        var current = CaptureLocationTarget();
        var roots = controller.Sessions.Where(x => !x.Exited).DistinctBy(x => x.ProcessId).ToDictionary(x => x.ProcessId);
        var pids = roots.Keys.ToHashSet();
        List<ToolChoice> choices = [];
        try
        {
            using var activity = statusBar.Activity.Begin("Reading local ports…");
            var entries = await Task.Run(() =>
            {
                var parents = ListenerProcesses.Parents();
                var rows = LocalListeners.Read();
                var names = rows.Select(x => x.Pid).Distinct().ToDictionary(x => x, ListenerProcesses.Name);
                return rows.Select(row => (Row: row, Name: names[row.Pid],
                    Root: ListenerProcesses.Owner(row.Pid, parents, pids))).ToArray();
            });
            if (!current()) return;
            foreach (var (row, name, root) in entries)
            {
                var owner = root is { } pid ? roots[pid] : null;
                var terminalText = owner is null ? "" : $" · {ShellName(owner.Shell)} PID {owner.ProcessId}";
                var title = $"{row.Port,5}    {name,-20}   PID {row.Pid,-7}   {row.Address}";
                var detail = $"{row.Endpoint} · TCP listening{terminalText}";
                choices.Add(new(title, detail, () =>
                {
                    var actions = new List<ToolChoice>();
                    if (row.BrowserUrl is { } url)
                        actions.Add(new("Open in browser", url, () =>
                            ActiveTerminal.OpenLinkAsync(new LinkHit(url, url, default, false))));
                    if (owner is not null)
                        actions.Add(new("Go to terminal", terminalText, async () =>
                        {
                            if (!controller.Sessions.Any(s => s.Id == owner.Id && !s.Exited &&
                                s.StartedUtcTicks == owner.StartedUtcTicks)) { Refuse(CommandAvailability.Outdated); return; }
                            await JumpToTerminalAsync(owner.Id);
                        }));
                    actions.Add(new("Process details", detail, () => ToolPicker.InspectAsync(Dialogs, name,
                        $"Process    {name}\nPID        {row.Pid}\nTCP        {row.Endpoint}\nState      Listening\n" +
                        $"Terminal   {terminalText.TrimStart(' ', '·') switch { "" => "Unknown", var label => label }}")));
                    actions.Add(new("Copy endpoint", row.Endpoint, () => ActiveTerminal.CopyAsync(row.Endpoint)));
                    actions.Add(new("Watch port", "Notify when this listener closes or changes owner.",
                        () => ToggleListenerWatch(row.Port, row)));
                    return ToolPicker.ShowAsync(Dialogs, Notices, row.Endpoint, actions, current);
                }));
            }
            if (filter is { } port && !entries.Any(e => e.Row.Port == port))
                choices.Insert(0, new($"Watch port {port}", "No listener. Notify when the port opens.", () => ToggleListenerWatch(port, null)));
        }
        catch (Exception ex) when (ex is Win32Exception or IOException) { Refuse(ex.Message); return; }
        if (listenerWatch is not null)
            choices.Insert(0, new($"Stop watching port {watchedPort}", "Cancel this window's port watch", () =>
            {
                listenerWatch?.Cancel();
                return Task.CompletedTask;
            }));
        choices.Add(new("Refresh", "Read the local TCP listener tables again.", () => ShowPortsAsync(filter)));
        await ToolPicker.ShowAsync(Dialogs, Notices, "Port Explorer · Local TCP", choices, current, "Port, address, process, PID…", filter?.ToString());
    }

    private Task ToggleListenerWatch(int port, LocalListener? original)
    {
        listenerWatch?.Cancel();
        var watch = new CancellationTokenSource();
        listenerWatch = watch;
        watchedPort = port;
        Notify($"Watching TCP port {port}.", NoticeSeverity.Information, new NoticeAction("Stop", () =>
        {
            if (watch == listenerWatch) watch.Cancel();
            return Task.CompletedTask;
        }));
        RefreshDockWatch();
        _ = ObservePortAsync(port, original, watch);
        return Task.CompletedTask;
    }

    private async Task ObservePortAsync(int port, LocalListener? original, CancellationTokenSource watch)
    {
        try
        {
            while (!closing && watch == listenerWatch)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), watch.Token);
                if (closing) return;
                var snapshot = await Task.Run(LocalListeners.Read, watch.Token);
                if (closing || watch != listenerWatch || watch.IsCancellationRequested) return;
                if (original is null ? !snapshot.Any(row => row.Port == port) : snapshot.Contains(original)) continue;
                Notify($"TCP port {port} changed.", NoticeSeverity.Information,
                    new NoticeAction("Show port", () => ShowPortsAsync(port)));
                return;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is Win32Exception or IOException) { if (!closing) Refuse(ex.Message); }
        finally
        {
            if (watch == listenerWatch)
            {
                listenerWatch = null;
                if (!closing) RefreshDockWatch();
            }
            watch.Dispose();
        }
    }
}
