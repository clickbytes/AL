using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static AL.Desktop.ResourceDisplay;
using static AL.Desktop.WorkspaceStyle;

namespace AL.Desktop;

internal sealed class ResourcesView : Border
{
    private readonly ResourceDisplay display;
    private readonly TextBlock host;
    private readonly Grid domains;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush track;
    private TerminalDomainsSnapshot? renderedDomains;
    private bool rendered;

    internal event Action? Reload;
    internal event Action? Manage;
    internal event Action<ResourceTarget, int>? ApplyLimit;

    internal ResourcesView(IBrush surface, IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush selected)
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
        host = Label("Session host unavailable", muted);
        domains = new Grid { ColumnDefinitions = new ColumnDefinitions("1.2*,*,*,*,1.5*") };
        display = new ResourceDisplay("Resources", text, muted, accent, border, reloadWithoutSession: true);
        display.Reload += () => Reload?.Invoke();
        display.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        Child = new ScrollEdgeShadows(new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(8, 4, 8, 12), MaxWidth = 860,
                Children =
                {
                    Strip(Label("Resources", text), border, manage), Inset(host),
                    Strip(WorkspaceStyle.SectionHeading("Computer and group capacity", accent), border), Inset(domains),
                    Inset(Label("Bars show reserved terminals. CPU readings are available only for individual terminals.", muted)),
                    display
                }
            }
        });
        UpdateDomains(null);
    }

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
