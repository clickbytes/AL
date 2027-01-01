using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using static AL.Desktop.WorkspaceStyle;

namespace AL.Desktop;

/// <summary>The Resources page: the running terminals, the limits of the selected one and the details.</summary>
internal sealed class ResourcesView : ToolPage
{
    private readonly TerminalUsageTable table;
    private readonly TextBlock totals;
    private readonly ResourceDisplay display;
    private readonly CapacityTable capacity;
    private readonly EmptyState offline;
    private readonly EmptyState idle;
    private IReadOnlyList<TerminalUsageRow> rows = [];
    private Guid? selected;
    private ResourceViewState? state;

    internal event Action? Reload;
    internal event Action? Manage;
    internal event Action? Reconnect;
    internal event Action? NewScreen;
    internal event Action<Guid?>? RowSelected;
    internal event Action<Guid>? ShowRequested;
    internal event Action<ResourceTarget, AL.Session.Contracts.TerminalJobLimits>? ApplyLimit;

    internal ResourcesView(IBrush surface, IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush track)
        : base("Resources", "What your terminals use and how much they may use.", text, muted)
    {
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
        table = new TerminalUsageTable(text, muted, border);
        table.Selected += id => RowSelected?.Invoke(id);
        table.Opened += id => ShowRequested?.Invoke(id);
        totals = Label("", muted);
        totals.Name = "ResourceTotals";
        display = new ResourceDisplay("Resources", text, muted, accent, border) { IsVisible = false };
        display.Reload += () => Reload?.Invoke();
        display.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        capacity = new CapacityTable(text, muted, accent, track);
        var details = new StackPanel { Spacing = 8, Children = { display.Details, capacity } };
        SetBody(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                table, totals, display, ResourceDisplay.DetailsSection(details, text, "ResourcesDetails")
            }
        }, manage);
    }

    internal void ShowHost(bool connected, int running) =>
        ShowEmpty(!connected ? offline : running == 0 ? idle : null);

    internal void ShowRows(IReadOnlyList<TerminalUsageRow> read, Guid? chosen)
    {
        rows = read;
        selected = chosen;
        table.Show(read, chosen);
        totals.Text = TerminalUsageSource.Totals(read);
        Render();
    }

    internal void Update(ResourceViewState next)
    {
        state = next;
        capacity.Update(next.Domains);
        Render();
    }

    private void Render()
    {
        var row = rows.FirstOrDefault(item => item.Session == selected);
        display.IsVisible = row is not null && state?.Target.Session == row.Session;
        display.Details.IsVisible = display.IsVisible;
        if (!display.IsVisible) return;
        display.ShowTerminal(row!.Name);
        // A terminal that this window does not hold has no reading of its own; the sampler has one.
        display.Update(state! with
        {
            Resources = row!.Snapshot ?? state!.Resources,
            Message = state!.Session is null ? null : state!.Message
        });
    }
}
