using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static AL.Desktop.ResourceDisplay;
using static AL.Desktop.WorkspaceStyle;

namespace AL.Desktop;

internal sealed class ResourcesView : ToolPage
{
    private readonly ResourceDisplay display;
    private readonly TextBlock host;
    private readonly Grid domains;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush track;
    private readonly EmptyState offline;
    private readonly EmptyState idle;
    private TerminalDomainsSnapshot? renderedDomains;
    private bool rendered;

    internal event Action? Reload;
    internal event Action? Manage;
    internal event Action? Reconnect;
    internal event Action? NewScreen;
    internal event Action<ResourceTarget, int>? ApplyLimit;

    internal ResourcesView(IBrush surface, IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush selected)
        : base("Resources", "What your terminals use and how much they may use.", text, muted)
    {
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        track = selected;
        var manage = WorkspaceButtonStyle.CreateOutline("Projects & budgets…", accent, border, "OpenResourceManager");
        WorkspaceButtonStyle.SetIcon(manage, WorkspaceIcon.Resources);
        manage.Click += (_, _) => Manage?.Invoke();
        Background = surface;
        BorderBrush = border;
        var reconnect = WorkspaceButtonStyle.CreateOutline("Reconnect", text, border, "EmptyReconnect");
        reconnect.Click += (_, _) => Reconnect?.Invoke();
        offline = new EmptyState(WorkspaceIcon.Resources, "The session host is offline.", reconnect, muted);
        var screen = WorkspaceButtonStyle.CreateOutline("New screen", text, border, "EmptyNewScreen");
        screen.Click += (_, _) => NewScreen?.Invoke();
        idle = new EmptyState(WorkspaceIcon.Terminal, "No terminals are running.", screen, muted);
        host = Label("Session host unavailable", muted);
        domains = new Grid { ColumnDefinitions = new ColumnDefinitions("1.2*,*,*,*,1.5*") };
        display = new ResourceDisplay("Resources", text, muted, accent, border, reloadWithoutSession: true);
        display.Reload += () => Reload?.Invoke();
        display.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        SetBody(new StackPanel
        {
            Children =
            {
                Inset(host),
                Strip(WorkspaceStyle.SectionHeading("Computer and group capacity", accent), border), Inset(domains),
                Inset(Label("Bars show reserved terminals. CPU readings are available only for individual terminals.", muted)),
                display
            }
        }, manage);
        UpdateDomains(null);
    }

    internal void ShowHost(bool connected, int running) =>
        ShowEmpty(!connected ? offline : running == 0 ? idle : null);

    internal void Update(ResourceViewState state)
    {
        host.Text = state.Target.Generation == Guid.Empty ? "Session host unavailable" : "Connected to the session host";
        UpdateDomains(state.Domains);
        display.Update(state);
    }

    private void UpdateDomains(TerminalDomainsSnapshot? snapshot)
    {
        if (rendered && (ReferenceEquals(snapshot, renderedDomains) ||
            snapshot is not null && renderedDomains is { } previous &&
            snapshot.RootSlotLimit == previous.RootSlotLimit && snapshot.RootReservedSlots == previous.RootReservedSlots &&
            snapshot.Domains.SequenceEqual(previous.Domains)))
            return;

        rendered = true;
        renderedDomains = snapshot;
        domains.Children.Clear();
        domains.RowDefinitions.Clear();
        if (snapshot is null)
        {
            var unknown = Label("Terminal limits unavailable", muted);
            Grid.SetColumnSpan(unknown, 5);
            AddCell(domains, unknown, 0, 0);
            return;
        }
        string[] columns = ["Scope", "Reserved", "Terminal limit", "Effective", "Reserved share"];
        for (var index = 0; index < columns.Length; index++)
            AddCell(domains, Label(columns[index], muted), 0, index);
        AddDomain(1, "Host", snapshot.RootReservedSlots, snapshot.RootSlotLimit, null);
        for (var index = 0; index < snapshot.Domains.Length; index++)
        {
            var domain = snapshot.Domains[index];
            AddDomain(index + 2, LimitGroups.Label(domain.Id), domain.ReservedSlots, domain.SlotLimit, domain.EffectiveSlotLimit);
        }
    }

    private void AddDomain(int row, string scope, int reserved, int limit, int? effective)
    {
        AddCell(domains, Label(scope, text), row, 0);
        AddCell(domains, Label(reserved.ToString(), text), row, 1);
        AddCell(domains, Label(limit.ToString(), text), row, 2);
        AddCell(domains, Label(effective?.ToString() ?? "—", text), row, 3);
        if (limit <= 0)
        {
            AddCell(domains, Label("—", muted), row, 4);
            return;
        }

        // Only compare reservations with this scope's own slot limit.
        var ratio = Math.Clamp((double)reserved / limit, 0, 1);
        var meter = new Grid { Height = 5, Background = track, VerticalAlignment = VerticalAlignment.Center };
        meter.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(ratio, GridUnitType.Star)));
        meter.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1 - ratio, GridUnitType.Star)));
        meter.Children.Add(new Border { Background = accent });
        Grid.SetRow(meter, row);
        Grid.SetColumn(meter, 4);
        ToolTip.SetTip(meter, $"{reserved} of {limit} terminals reserved");
        domains.Children.Add(meter);
    }
}
