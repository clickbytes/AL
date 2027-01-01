using System.Data.Common;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static AL.Desktop.WorkspaceStyle;

namespace AL.Desktop;

internal sealed class BudgetWindow : AlWindow
{
    private const string Saving = "Saving…";
    private const string Applying = "Applying…";
    private readonly BudgetWorkspace source;
    private readonly Func<Guid, Task<string>> openSession;
    private readonly IBrush primary, secondary, highlight, border;
    private readonly BudgetSelection selection = new();
    private readonly BudgetNavigator navigator;
    private readonly Button discard;
    private BudgetTarget[] items = [];
    private readonly Dictionary<(Guid Screen, WorkspaceSessionLink Link), TextBlock> confirmed = [];
    private Dictionary<WorkspaceSessionLink, int?> caps = [];
    private Dictionary<WorkspaceSessionLink, StartedLimits> started = [];
    private int revision;
    private bool discardOnClose;
    private readonly StackPanel fields = new() { Spacing = 6 };
    private readonly TextBlock title, subtitle, hostStatus, preview, status;
    private readonly BusyIndicator activity;
    private readonly TextBox project = new() { Name = "BudgetProject", IsReadOnly = true, Watermark = "Unassigned", Width = 230, MaxLength = 80 };
    private readonly TextBox total = CpuField("SessionBudget");
    private readonly Button apply, save, refresh, resume;
    private readonly Dictionary<WorkspaceSessionLink, TextBox> overrides = [];
    private readonly Dictionary<Guid, TextBox> limits = [];
    private readonly Dictionary<(Guid Screen, WorkspaceSessionLink Link), TextBlock> shares = [];
    private readonly CancellationTokenSource lifetime = new();
    private Dictionary<Guid, WorkspaceBudget> policies = [];
    private Dictionary<Guid, WorkspaceProject> projectsBySession = [];
    private BudgetTarget? selected;
    private BudgetHostSummary? host;
    private bool busy;

    internal BudgetWindow(BudgetWorkspace source, TerminalTheme theme, Func<Guid, Task<string>> openSession,
        IBrush surface, IBrush background, IBrush text,
        IBrush muted, IBrush accent, IBrush divider)
    {
        this.source = source;
        this.openSession = openSession;
        ApplyWorkspaceTheme(theme, new ThemeColors(theme));
        (primary, secondary, highlight, border) = (text, muted, accent, divider);
        Title = "Projects & budgets";
        Width = 980; Height = 760; MinWidth = 720; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = background;
        title = Label("Choose a session", text);
        title.FontSize = 19; title.FontWeight = FontWeight.SemiBold;
        subtitle = Label("", muted);
        hostStatus = Label("", muted);
        hostStatus.Name = "BudgetHostStatus";
        AutomationProperties.SetLiveSetting(hostStatus, AutomationLiveSetting.Polite);
        preview = Label("", text);
        preview.Name = "BudgetPreview";
        status = Label("", muted);
        status.Name = "BudgetStatus";
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        activity = new BusyIndicator(accent, status) { Name = "BudgetActivity" };
        refresh = WorkspaceButtonStyle.CreateOutline("Refresh", text, divider, "RefreshBudgets");
        WorkspaceButtonStyle.SetIcon(refresh, WorkspaceIcon.Refresh);
        resume = WorkspaceButtonStyle.CreateOutline("Open session", text, divider, "ResumeBudgetSession");
        WorkspaceButtonStyle.SetIcon(resume, WorkspaceIcon.Resume);
        save = WorkspaceButtonStyle.CreateOutline("Save policy", text, divider, "SaveBudgets");
        WorkspaceButtonStyle.SetIcon(save, WorkspaceIcon.Save);
        apply = WorkspaceButtonStyle.CreateOutline("Apply to live terminals", accent, accent, "ApplyBudgets");
        OperationButtonState.ReserveWidth(save, Saving);
        OperationButtonState.ReserveWidth(apply, Applying);
        discard = WorkspaceButtonStyle.CreateOutline("Discard edits", muted, divider, "DiscardBudgetDraft");
        navigator = new BudgetNavigator(selection, refresh, text, muted, accent, divider);
        navigator.Choose += async id => await ChangeAsync(id);
        navigator.FocusScreen += id =>
        {
            if (limits.TryGetValue(id, out var field)) { field.Focus(); field.BringIntoView(); }
        };
        var nav = new Border { Background = surface, Child = navigator };
        var splitter = new GridSplitter { Background = divider, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1);
        var editor = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(0, 0, 14, 14),
            Children =
            {
                title, subtitle, hostStatus, Row("Project", project),
                WorkspaceStyle.SectionHeading("CPU budget · % of host", accent),
                Row("Whole session", total), fields,
                Label("Blank terminal fields inherit the group share or the Settings default. Session and screen budgets cap the sum of unique terminals.", muted),
                Label("Save stores settings only. Apply replaces the listed caps across all views. " +
                    "Omitted terminals keep their limits, and so does an agent or extension terminal for which " +
                    "no value sets one. Saved group budgets are reconciled on layout autosave when write access " +
                    "is available.", muted)
            }
        };
        var footer = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(0, 10, 0, 0),
            Children = { preview, activity, new WrapPanel { ItemSpacing = 8, LineSpacing = 6, Children = { resume, discard, save, apply } } }
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        var right = new DockPanel { Margin = new Thickness(22), Children = { footer, new ScrollViewer { Content = editor } } };
        Grid.SetColumn(right, 2);
        var body = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(270, GridUnitType.Pixel) { MinWidth = 224, MaxWidth = 340 },
                new ColumnDefinition(3, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star) },
            Children = { nav, splitter, right }
        };
        Content = WithTitleBar(body, surface, text, muted, divider);
        Opened += async (_, _) => await LoadAsync(source.Id);
        Closing += (_, e) =>
        {
            if (selection.Count == 0 || discardOnClose || e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true;
            discardOnClose = true;
            status.Text = $"Unsaved edits in {selection.Count} sessions. Close again to discard all.";
        };
        source.Controller.Changed += HostChanged;
        Closed += (_, _) =>
        {
            source.Controller.Changed -= HostChanged;
            lifetime.Cancel();
        };
        discard.Click += async (_, _) =>
        {
            if (selected is not { } target) return;
            selection.Forget(target.Id);
            selected = null;
            await ChangeAsync(target.Id);
        };
        refresh.Click += async (_, _) => await LoadAsync(selected?.Id ?? source.Id);
        total.PropertyChanged += EditorChanged;
        project.PropertyChanged += EditorChanged;
        save.Click += async (_, _) => await PerformAsync(false);
        apply.Click += async (_, _) => await PerformAsync(true);
        resume.Click += async (_, _) =>
        {
            if (selected is not { Live: false } target || busy) return;
            SetBusy(true);
            try
            {
                var message = await openSession(target.Id);
                await LoadAsync(target.Id);
                status.Text = message;
            }
            finally { SetBusy(false); }
        };
        SetBusy(true);
    }

    private static TextBox CpuField(string name) => new()
    {
        Name = name, Width = 74, HorizontalAlignment = HorizontalAlignment.Right,
        MaxLength = 6, Watermark = "—"
    };

    private Control Row(string label, TextBox field)
    {
        AutomationProperties.SetName(field, label);
        DockPanel.SetDock(field, Dock.Right);
        return new DockPanel { Children = { field, Label(label, primary) } };
    }

    internal Task ShowSessionAsync(Guid id) => busy ? Task.CompletedTask : LoadAsync(id);

    private async Task LoadAsync(Guid preferred)
    {
        SetBusy(true);
        status.Text = "Reading saved sessions…";
        try
        {
            var stored = await Task.Run(() => (Policies: source.Stores.Budgets().Load(),
                Entries: source.Stores.Catalog().List(), Projects: source.Stores.Projects().Load()));
            if (lifetime.IsCancellationRequested) return;
            projectsBySession = (from member in stored.Projects.Membership
                join project in stored.Projects.Projects on member.Value equals project.Id
                select (member.Key, Project: project)).ToDictionary(item => item.Key, item => item.Project);
            policies = stored.Policies;
            foreach (var id in policies.Keys.Concat(projectsBySession.Keys).Distinct().ToArray())
                policies[id] = Saved(id) with { Project = projectsBySession.GetValueOrDefault(id)?.Name ?? "" };
            items = source.LiveBudgets().Concat(stored.Entries.Select(entry =>
                new BudgetTarget(entry.WorkspaceId, SessionSummary.DisplayName(entry), [], [], false)))
                .DistinctBy(item => item.Id).ToArray();
            await ChangeAsync(preferred);
        }
        catch (Exception e) when (Expected(e)) { items = []; Select(null); status.Text = e.Message; }
        finally { SetBusy(false); }
    }

    private async Task ChangeAsync(Guid id)
    {
        var request = ++revision;
        SetBusy(true);
        host = null;
        hostStatus.IsVisible = true;
        hostStatus.Text = "Checking session host…";
        foreach (var cell in confirmed.Values) cell.Text = "—";
        try
        {
            var item = items.FirstOrDefault(i => i.Id == id) ?? items.FirstOrDefault();
            if (item is { Live: true })
                item = source.LiveBudgets().FirstOrDefault(t => t.Id == item.Id) ?? (item with { Live = false, Members = [] });
            if (item is { Live: false })
            {
                var snapshot = await Task.Run(() => source.Stores.Open().Latest(item.Id));
                if (request != revision || lifetime.IsCancellationRequested) return;
                item = item with { Screens = CpuBudgetPlanner.Describe(snapshot?.Windows ?? []), SavedAt = snapshot?.Info.CreatedUtc };
            }
            if (item is not null)
            {
                var result = await BudgetReadings.ReadHostAsync(source.Controller, item, lifetime.Token);
                if (request != revision || lifetime.IsCancellationRequested) return;
                (host, item) = result;
            }
            Select(item);
            if (item is { Live: true } && host is not null) await ReadCapsAsync(item);
        }
        catch (Exception e) when (Expected(e))
        {
            if (request != revision || lifetime.IsCancellationRequested) return;
            Select(null);
            status.Text = e.Message;
        }
        finally { if (request == revision) SetBusy(false); }
    }

    private async Task ReadCapsAsync(BudgetTarget target)
    {
        var request = revision;
        var checkedHost = host;
        bool Current() => request == revision && !lifetime.IsCancellationRequested &&
            checkedHost == host && checkedHost?.IsCurrent(source.Controller) == true;
        var readings = await BudgetReadings.ReadAsync(target, Current, lifetime.Token);
        if (!Current()) return;
        (caps, started) = readings;
        foreach (var (key, cell) in confirmed)
            cell.Text = Display(key.Link, caps, "N/A");
    }

    private void HostChanged()
    {
        if (host is null || host.IsCurrent(source.Controller)) return;
        host = null;
        if (selected is { } target) Select(target with { Members = [] });
    }

    private static string Display(WorkspaceSessionLink link, Dictionary<WorkspaceSessionLink, int?> values,
        string missing) =>
        values.TryGetValue(link, out var value) ? ResourceFormatting.CpuCap(value) : missing;

    private static Grid Columns(Control name, Control budget, Control plan, Control host)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,80,120,66") };
        Grid.SetColumn(budget, 1);
        Grid.SetColumn(plan, 2);
        Grid.SetColumn(host, 3);
        foreach (var control in new[] { name, budget, plan, host }) grid.Children.Add(control);
        return grid;
    }

    private void Select(BudgetTarget? item)
    {
        selected = null;
        fields.Children.Clear();
        limits.Clear();
        overrides.Clear();
        shares.Clear();
        confirmed.Clear();
        caps.Clear();
        started.Clear();
        navigator.ShowItems(items, policies, item);
        title.Text = item?.Name ?? "No sessions yet";
        subtitle.Text = item is null ? "Start a terminal or open a saved session." :
            item.Live ? "Open session · host readings at last refresh" :
            item.SavedAt is { } time ? $"Saved session · {time.LocalDateTime:g}" : "No saved layout";
        hostStatus.IsVisible = item is not null;
        hostStatus.Text = item is null ? "" : host?.Describe(item) ?? "Session host unavailable · terminal links could not be checked";
        var draft = item is null ? BudgetDraft.From(WorkspaceBudget.Empty) : selection.Get(item.Id, Saved(item.Id));
        project.Text = draft.Project;
        total.Text = draft.Total;
        TextBlock Cell(string text, IBrush color)
        {
            var cell = Label(text, color);
            cell.HorizontalAlignment = HorizontalAlignment.Right;
            return cell;
        }
        if (item is not null)
            fields.Children.Add(Columns(Label("Screen / terminal", secondary), Cell("Budget %", secondary),
                Cell("Plan", secondary), Cell("Host cap", secondary)));
        var shared = (item?.Screens ?? []).SelectMany(s => s.Terminals).GroupBy(t => t)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        foreach (var screen in item?.Screens ?? [])
        {
            var field = CpuField($"ScreenBudget_{screen.Id:N}");
            field.Text = draft.Screens.GetValueOrDefault(screen.Id, "");
            field.PropertyChanged += EditorChanged;
            limits.Add(screen.Id, field);
            AutomationProperties.SetName(field, screen.Title);
            var group = new StackPanel { Spacing = 3 };
            var title = Label(screen.Title, primary);
            var choice = CpuShareChoice.For(field, $"ScreenBudgetChoice_{screen.Id:N}",
                $"CPU budget of {screen.Title}");
            var header = Columns(title, field, choice, new Border());
            Grid.SetColumnSpan(choice, 2);
            group.Children.Add(header);
            var index = 0;
            foreach (var link in screen.Terminals)
            {
                var share = Cell("", highlight);
                var live = Cell("—", secondary);
                live.Name = index == 0 ? $"HostBudget_{screen.Id:N}" : $"HostBudget_{screen.Id:N}_{index}";
                index++;
                shares.Add((screen.Id, link), share);
                confirmed.Add((screen.Id, link), live);
                var caption = item!.Members.TryGetValue(link, out var member) ?
                    $"{member.Shell} · {member.Pid}" + (member.Writer ? "" : " · Read-only") :
                    host?.DescribeLink(link) ?? (item.Live ? "Unavailable" : "Saved terminal");
                var label = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };

                label.Children.Add(Label(caption + (shared.Contains(link) ? " · Shared" : ""), secondary));
                Control editor = new Border();
                if (!overrides.ContainsKey(link))
                {
                    var terminal = CpuField($"TerminalBudget_{link.OwnerGeneration:N}_{link.SessionId:N}");
                    terminal.Text = draft.Terminals.GetValueOrDefault(link, "");
                    terminal.PropertyChanged += EditorChanged;
                    AutomationProperties.SetName(terminal, $"Terminal CPU override for {caption}");
                    overrides.Add(link, terminal);
                    editor = terminal;
                }
                group.Children.Add(Columns(label, editor, share, live));
            }
            if (screen.Missing > 0) group.Children.Add(Label($"{screen.Missing} unlinked", secondary));
            fields.Children.Add(new Border { BorderBrush = border, BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 5, 0, 0), Child = group });
        }
        selected = item;
        status.Text = "";
        preview.Text = "";
        SetBusy(busy);
    }

    private CpuAllocation[] Plan(BudgetTarget target, WorkspaceBudget policy)
    {
        var projectDefault = projectsBySession.GetValueOrDefault(target.Id)?.DefaultCpuBasisPoints;
        return CpuBudgetPlanner.Plan(target.Screens, policy, projectDefault ?? source.DefaultBudgetCpu,
            projectDefault is null ? WorkspaceBudgetAllocationSource.Settings : WorkspaceBudgetAllocationSource.Project);
    }

    private WorkspaceBudget Saved(Guid id) => policies.GetValueOrDefault(id) ?? WorkspaceBudget.Empty;

    private BudgetDraft Draft() => new(project.Text ?? "", total.Text ?? "",
        limits.ToDictionary(p => p.Key, p => p.Value.Text ?? ""))
        { Terminals = overrides.ToDictionary(p => p.Key, p => p.Value.Text ?? "") };

    private WorkspaceBudget ReadPolicy() => Draft().Parse(Saved(selected!.Id), limits.Keys);

    private void SetBusy(bool value)
    {
        busy = value;
        navigator.IsEnabled = discard.IsEnabled = !value;
        project.IsEnabled = total.IsEnabled = fields.IsEnabled = !value && selected is not null;
        resume.IsVisible = selected is { Live: false };
        resume.IsEnabled = !value && selected?.Screens.Length > 0;
        UpdatePreview();
    }

    private void EditorChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty || busy || selected is null) return;
        status.Text = "";
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        save.IsEnabled = apply.IsEnabled = false;
        if (selected is not { } target || busy) return;
        discardOnClose = false;
        selection.Remember(target.Id, Saved(target.Id), Draft());
        discard.IsVisible = selection.Dirty(target.Id);
        foreach (var label in shares.Values) label.Text = "";
        try
        {
            var policy = ReadPolicy();
            var plan = Plan(target, policy);
            var allocations = plan.ToDictionary(a => a.Terminal);
            // A terminal with a limit of its own does not always get what the plan says.
            var written = OwnLimits.Written(plan, started);
            var values = written.ToDictionary(a => a.Terminal, a => a.BasisPoints);
            foreach (var (key, cell) in shares)
            {
                var allocation = allocations[key.Link];
                cell.Text = values.TryGetValue(key.Link, out var value)
                    ? $"{ResourceFormatting.CpuCap(value)}\n{allocation.Source}" : "Keeps its\nown limit";
                var session = policy.SessionCpu is int cpu ? $"Session {ResourceFormatting.Percent(cpu)}" : "No session limit";
                var screen = policy.Screens.TryGetValue(key.Screen, out var limit) ? $"screen {ResourceFormatting.Percent(limit)}" : "no screen limit";
                var most = ResourceFormatting.Percent(AL.Session.Contracts.TerminalResourceSnapshot.CpuPolicyMaxBasisPoints);
                ToolTip.SetTip(cell, $"{session} · {screen} · Settings default " +
                    $"{ResourceFormatting.CpuCap(source.DefaultBudgetCpu)} · {most} maximum per limited terminal");
            }
            save.IsEnabled = true;
            var ready = target.Live && written.Length > 0 && written.All(a =>
                target.Members.TryGetValue(a.Terminal, out var member) && member.Writer && caps.ContainsKey(a.Terminal));
            apply.IsEnabled = ready;
            preview.Text = plan.Length == 0 ? "No linked terminals."
                : Planned(written, plan.Length - written.Length, policy.SessionCpu) +
                (ready || written.Length == 0 ? "" : target.Live
                    ? "\nTake control and refresh to verify all affected caps."
                    : "\nResume and take control to apply.");
        }
        catch (InvalidOperationException e) { preview.Text = e.Message; }
    }

    // A terminal without a limit adds nothing to the sum, so it is counted apart.
    private static string Planned(CpuAllocation[] written, int kept, int? session)
    {
        static string Terminals(int count) => $"{count} {(count == 1 ? "terminal" : "terminals")}";
        var own = OwnLimits.Kept(kept);
        if (written.Length == 0) return own;
        if (own.Length > 0) own = $" · {own}";
        var limited = written.Count(a => a.BasisPoints is not null);
        if (limited == 0) return $"No limit for {Terminals(written.Length)}{own}";
        var sum = written.Sum(a => a.BasisPoints ?? 0);
        var unused = session is int max ? $" · {ResourceFormatting.Percent(max - sum)} unused" : "";
        var free = limited < written.Length ? $" · {written.Length - limited} without a limit" : "";
        return $"Planned {ResourceFormatting.Percent(sum)} across {Terminals(limited)}{unused}{free}{own}";
    }

    private async Task PerformAsync(bool live)
    {
        if (selected is not { } target || busy || !(live ? apply : save).IsEnabled) return;
        SetBusy(true);
        using var feedback = OperationButtonState.Begin(live ? apply : save, live ? Applying : Saving);
        try
        {
            var policy = ReadPolicy();
            if (live)
            {
                var plan = Plan(target, policy);
                status.Text = "";
                CpuBudgetResult result;
                var writes = OwnLimits.Written(plan, started).Length;
                using (var pending = activity.Begin("Verifying live limits…", writes))
                    result = await source.ApplyBudgetAsync(target, plan, lifetime.Token, pending.Report);
                if (lifetime.IsCancellationRequested) return;
                await ChangeAsync(target.Id);
                if (!lifetime.IsCancellationRequested)
                {
                    var message = result.Message + " Saved policy unchanged.";
                    status.Text = string.IsNullOrEmpty(status.Text) ? message : $"{message} {status.Text}";
                }
            }
            else
            {
                await Task.Run(() => source.Stores.Budgets().Save(target.Id, policy, target.Name));
                selection.Forget(target.Id);
                await LoadAsync(target.Id);
                if (!lifetime.IsCancellationRequested)
                    status.Text = $"Policy saved. Live limits were not changed. {status.Text}".TrimEnd();
            }
        }
        catch (Exception e) when (Expected(e)) { status.Text = e.Message; }
        finally { SetBusy(false); }
    }

    private static bool Expected(Exception e) => e is DbException or IOException or InvalidDataException or InvalidOperationException
        or UnauthorizedAccessException or ArgumentException or FormatException or OperationCanceledException;
}
