using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static AL.Desktop.ResourceDisplay;
using static AL.Desktop.WorkspaceStyle;

namespace AL.Desktop;

/// <summary>How many new terminals the host and its groups can still take.</summary>
internal sealed class CapacityTable : StackPanel
{
    private readonly Grid domains = new() { ColumnDefinitions = new ColumnDefinitions("1.2*,*,*,*,1.5*") };
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush track;
    private TerminalDomainsSnapshot? renderedDomains;
    private bool rendered;

    internal CapacityTable(IBrush text, IBrush muted, IBrush accent, IBrush track)
    {
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.track = track;
        Children.Add(WorkspaceStyle.SectionHeading("Capacity for new terminals", accent));
        Children.Add(Label("A new terminal reserves a share of the host. When no share is free, AL cannot start one.", muted));
        Children.Add(domains);
        Update(null);
    }

    internal void Update(TerminalDomainsSnapshot? snapshot)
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
        IsVisible = snapshot is not null;
        if (snapshot is null) return;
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
