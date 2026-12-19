using System.Data.Common;
using System.Globalization;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static AL.Desktop.ResourceDisplay;

namespace AL.Desktop;

internal sealed class BudgetWindow : Window
{
    private readonly TerminalWindow source;
    private readonly IBrush primary, secondary, highlight, border;
    private readonly StackPanel sessions = new() { Spacing = 3 };
    private readonly StackPanel fields = new() { Spacing = 6 };
    private readonly TextBlock title, subtitle, preview, status;
    private readonly TextBox project = new() { Name = "BudgetProject", Watermark = "Unassigned", Width = 230, MaxLength = 80 };
    private readonly TextBox total = CpuField("SessionBudget");
    private readonly Button apply, save, refresh, resume;
    private readonly Dictionary<Guid, TextBox> limits = [];
    private readonly Dictionary<Guid, TextBlock> shares = [];
    private readonly CancellationTokenSource lifetime = new();
    private Dictionary<Guid, WorkspaceBudget> policies = [];
    private BudgetTarget? selected;
    private bool busy;

    internal BudgetWindow(TerminalWindow source, IBrush surface, IBrush background, IBrush text,
        IBrush muted, IBrush accent, IBrush divider)
    {
        this.source = source;
        (primary, secondary, highlight, border) = (text, muted, accent, divider);
        Title = "Resource manager";
        Width = 900; Height = 670; MinWidth = 720; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = background;
        title = Label("Choose a session", text);
        title.FontSize = 19; title.FontWeight = FontWeight.SemiBold;
        subtitle = Label("", muted);
        preview = Label("", text);
        preview.Name = "BudgetPreview";
        status = Label("", muted);
        status.Name = "BudgetStatus";
        refresh = ActionButton("RefreshBudgets", "Refresh", text, divider);
        resume = ActionButton("ResumeBudgetSession", "Resume session", text, divider);
        save = ActionButton("SaveBudgets", "Save policy", text, divider);
        apply = ActionButton("ApplyBudgets", "Apply to live terminals", accent, accent);
        var left = new DockPanel { Margin = new Thickness(12) };
        var heading = Strip(Label("Projects & sessions", text), divider, refresh);
        DockPanel.SetDock(heading, Dock.Top);
        left.Children.Add(heading);
        left.Children.Add(new ScrollViewer { Content = sessions });
        var nav = new Border { Width = 240, Background = surface, Child = left, BorderBrush = divider,
            BorderThickness = new Thickness(0, 0, 1, 0) };
        DockPanel.SetDock(nav, Dock.Left);
        var editor = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(0, 0, 14, 14),
            Children =
            {
                title, subtitle, Row("Project", project),
                WorkspaceStyle.SectionHeading("CPU budget · % of host", accent),
                Row("Whole session", total), fields,
                Label("Leave a field empty to omit its budget. Caps are divided across distinct terminals. The lowest applicable share wins, up to 5% per terminal.", muted),
                WorkspaceStyle.SectionHeading("Allocation preview", accent), preview,
                Label("Save stores the policy only. Apply replaces CPU caps for the listed live terminals, including shared views. Reapply after a layout change or resume. Omitted terminals keep their current caps.", muted)
            }
        };
        var footer = new StackPanel
        {
            Spacing = 10, Children = { status, new WrapPanel { ItemSpacing = 8, LineSpacing = 6, Children = { resume, save, apply } } }
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        var right = new DockPanel { Margin = new Thickness(22), Children = { footer, new ScrollViewer { Content = editor } } };
        Content = new DockPanel { Children = { nav, right } };
        Opened += async (_, _) => await LoadAsync(source.Workspace.Id);
        Closed += (_, _) => lifetime.Cancel();
        refresh.Click += async (_, _) => await LoadAsync(selected?.Id ?? source.Workspace.Id);
        total.TextChanged += (_, _) => UpdatePreview();
        project.TextChanged += (_, _) => UpdatePreview();
        save.Click += async (_, _) => await PerformAsync(false);
        apply.Click += async (_, _) => await PerformAsync(true);
        resume.Click += async (_, _) =>
        {
            if (selected is not { Live: false } target || busy) return;
            SetBusy(true);
            try
            {
                var message = await source.OpenCatalogEntryAsync(target.Id, history: false);
                await LoadAsync(target.Id);
                status.Text = message;
            }
            finally { SetBusy(false); }
        };
        SetBusy(true);
    }

    private static TextBox CpuField(string name) => new()
    {
        Name = name, Width = 96, HorizontalAlignment = HorizontalAlignment.Right,
        MaxLength = 6, Watermark = "—", FontSize = 13
    };

    private Control Row(string label, TextBox field)
    {
        AutomationProperties.SetName(field, label);
        DockPanel.SetDock(field, Dock.Right);
        return new DockPanel { Children = { field, Label(label, primary) } };
    }

    private async Task LoadAsync(Guid preferred)
    {
        SetBusy(true);
        status.Text = "Reading saved sessions…";
        try
        {
            var stored = await Task.Run(() =>
            {
                var policies = WorkspaceStorage.Budgets().Load();
                var store = WorkspaceStorage.Open();
                var items = WorkspaceStorage.Catalog().List().Select(entry =>
                {
                    var snapshot = store.LatestCompatible(entry.WorkspaceId);
                    return new BudgetTarget(entry.WorkspaceId, WorkspaceCatalogView.DisplayName(entry),
                        CpuBudgetPlanner.Describe(snapshot?.Windows ?? []), [], false);
                }).ToArray();
                return (policies, items);
            });
            if (lifetime.IsCancellationRequested) return;
            policies = stored.policies;
            var items = source.LiveBudgets().Concat(stored.items).DistinctBy(item => item.Id).ToArray();
            sessions.Children.Clear();
            foreach (var group in items.GroupBy(item => policies.GetValueOrDefault(item.Id)?.Project ?? "",
                StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key))
            {
                sessions.Children.Add(WorkspaceStyle.SectionHeading(group.Key == "" ? "Unassigned" : group.Key, highlight));
                foreach (var item in group.OrderByDescending(row => row.Live).ThenBy(row => row.Name))
                {
                    var name = items.Count(row => row.Name == item.Name) > 1 ? $"{item.Name} · {item.Id.ToString("N")[..6]}" : item.Name;
                    var button = ActionButton($"BudgetSession_{item.Id:N}", name, primary, border);
                    button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    button.Height = double.NaN;
                    button.Padding = new Thickness(9, 6);
                    button.Tag = item.Id;
                    button.Content = new StackPanel { Children = { Label(name, primary),
                        Label($"{(item.Live ? "Open" : "Saved")} · {item.Screens.Length} {(item.Screens.Length == 1 ? "screen" : "screens")}", secondary) } };
                    button.Click += (_, _) => Select(item);
                    sessions.Children.Add(button);
                }
            }
            Select(items.FirstOrDefault(item => item.Id == preferred) ?? items.FirstOrDefault());
        }
        catch (Exception e) when (Expected(e)) { sessions.Children.Clear(); Select(null); status.Text = e.Message; }
        finally { SetBusy(false); }
    }

    private void Select(BudgetTarget? item)
    {
        selected = null;
        fields.Children.Clear();
        limits.Clear();
        shares.Clear();
        foreach (var button in sessions.Children.OfType<Button>())
            button.BorderBrush = Equals(button.Tag, item?.Id) ? highlight : border;
        title.Text = item?.Name ?? "No sessions yet";
        subtitle.Text = item is null ? "Start a terminal or open a saved session." :
            item.Live ? "Open session · current layout" : "Saved session · last compatible layout";
        var policy = item is null ? WorkspaceBudget.Empty : policies.GetValueOrDefault(item.Id) ?? WorkspaceBudget.Empty;
        project.Text = policy.Project;
        total.Text = Format(policy.SessionCpu);
        foreach (var screen in item?.Screens ?? [])
        {
            var field = CpuField($"ScreenBudget_{screen.Id:N}");
            field.Text = Format(policy.Screens.TryGetValue(screen.Id, out var value) ? value : null);
            field.TextChanged += (_, _) => UpdatePreview();
            limits.Add(screen.Id, field);
            var share = Label("", highlight);
            share.Margin = new Thickness(8, 0, 14, 0);
            share.MaxWidth = 210;
            shares.Add(screen.Id, share);
            DockPanel.SetDock(field, Dock.Right);
            DockPanel.SetDock(share, Dock.Right);
            AutomationProperties.SetName(field, screen.Title);
            var missing = screen.Missing > 0 ? $" · {screen.Missing} unlinked" : "";
            fields.Children.Add(new DockPanel { Children = { field, share,
                Label($"{screen.Title}  ·  {screen.Terminals.Length} linked{missing}", primary) } });
        }
        selected = item;
        status.Text = "";
        preview.Text = "";
        SetBusy(busy);
    }

    private static string Format(int? points) => points is int value ?
        (value / 100m).ToString("0.##", CultureInfo.InvariantCulture) : "";

    private static int? Read(TextBox field)
    {
        var input = field.Text?.Trim();
        if (string.IsNullOrEmpty(input)) return null;
        if (!decimal.TryParse(input.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value is < 0.01m or > 100m || value * 100 != decimal.Truncate(value * 100))
            throw new InvalidOperationException("Enter 0.01–100% with at most two decimal places.");
        return (int)(value * 100);
    }

    private WorkspaceBudget ReadPolicy()
    {
        var values = new Dictionary<Guid, int>(policies.GetValueOrDefault(selected!.Id)?.Screens ?? new Dictionary<Guid, int>());
        foreach (var (id, field) in limits)
            if (Read(field) is int value) values[id] = value;
            else values.Remove(id);
        return new(project.Text?.Trim() ?? "", Read(total), values);
    }

    private void SetBusy(bool value)
    {
        busy = value;
        sessions.IsEnabled = refresh.IsEnabled = !value;
        project.IsEnabled = total.IsEnabled = fields.IsEnabled = !value && selected is not null;
        resume.IsVisible = selected is { Live: false };
        resume.IsEnabled = !value && selected?.Screens.Length > 0;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        save.IsEnabled = apply.IsEnabled = false;
        if (selected is not { } target || busy) return;
        foreach (var label in shares.Values) label.Text = "";
        try
        {
            var policy = ReadPolicy();
            var plan = CpuBudgetPlanner.Plan(target.Screens, policy);
            var allocations = plan.ToDictionary(a => a.Terminal, a => a.BasisPoints);
            foreach (var screen in target.Screens)
                shares[screen.Id].Text = string.Join("  ·  ", screen.Terminals.Where(allocations.ContainsKey).Select(link =>
                    (target.Members.TryGetValue(link, out var member) ? $"PID {member.Pid} → " : "") +
                    ResourceFormatting.Percent(allocations[link])));
            save.IsEnabled = true;
            var ready = target.Live && plan.Length > 0 && plan.All(a =>
                target.Members.TryGetValue(a.Terminal, out var member) && member.Writer);
            apply.IsEnabled = ready;
            var lines = plan.Select((a, i) =>
            {
                var label = target.Members.TryGetValue(a.Terminal, out var member) ?
                    $"PID {member.Pid}" : $"Terminal {i + 1}";
                return $"{label}    {ResourceFormatting.Percent(a.BasisPoints)}";
            });
            preview.Text = plan.Length == 0 ? "No linked terminals with a group budget." :
                string.Join("\n", lines) + (ready ? "" : target.Live ?
                    "\nTake control of every affected terminal and refresh." : "\nResume and take control to apply.");
        }
        catch (InvalidOperationException e) { preview.Text = e.Message; }
    }

    private async Task PerformAsync(bool live)
    {
        if (selected is not { } target || busy || !(live ? apply : save).IsEnabled) return;
        SetBusy(true);
        try
        {
            var policy = ReadPolicy();
            if (live)
            {
                var plan = CpuBudgetPlanner.Plan(target.Screens, policy);
                status.Text = await source.ApplyBudgetAsync(target, plan, lifetime.Token);
            }
            else
            {
                await Task.Run(() => WorkspaceStorage.Budgets().Save(target.Id, policy, target.Name));
                await LoadAsync(target.Id);
                if (status.Text == "") status.Text = "Policy saved. Live limits were not changed.";
            }
        }
        catch (Exception e) when (Expected(e)) { status.Text = e.Message; }
        finally { SetBusy(false); }
    }

    private static bool Expected(Exception e) => e is DbException or IOException or InvalidOperationException
        or UnauthorizedAccessException or ArgumentException or FormatException or OperationCanceledException;
}
