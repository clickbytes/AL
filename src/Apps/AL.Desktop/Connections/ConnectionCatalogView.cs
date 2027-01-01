using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class ConnectionCatalogView : ToolPage
{
    private readonly StackPanel rows = new() { Spacing = 8 };
    private readonly TextBox search = new() { Watermark = "Search connections" };
    private readonly Action refresh;
    private TerminalTheme theme;
    private readonly SolidColorBrush headerText;
    private readonly SolidColorBrush captionText;
    private readonly SolidColorBrush outline;
    private readonly EmptyState noConnections;
    private readonly EmptyState noMatch;
    private readonly Func<ConnectionProfile, WorkspaceAxis?, Guid?, Guid?, Task> connect;
    private ConnectionProfile[] profiles = [];
    private string? error;
    private readonly Dictionary<Guid, WorkspaceAxis?> connecting = [];

    internal ConnectionCatalogView(TerminalTheme theme, Action refresh, Func<ConnectionProfile, WorkspaceAxis?, Guid?, Guid?, Task> connect)
        : this(theme, refresh, connect, new(Color.Parse(theme.Text)), new(Color.Parse(theme.Muted)),
            new(Color.Parse(theme.Border)))
    {
    }

    private ConnectionCatalogView(TerminalTheme theme, Action refresh,
        Func<ConnectionProfile, WorkspaceAxis?, Guid?, Guid?, Task> connect,
        SolidColorBrush headerText, SolidColorBrush captionText, SolidColorBrush outline)
        : base("Connections", "Saved SSH and Remote Desktop connections.", headerText, captionText)
    {
        this.theme = theme;
        this.headerText = headerText;
        this.captionText = captionText;
        this.outline = outline;
        this.refresh = refresh;
        this.connect = connect;
        Background = Brush.Parse(theme.Background);
        noConnections = new EmptyState(WorkspaceIcon.Plug, "No saved connections yet.",
            AddButton("EmptyAddConnection"), captionText);
        var clear = WorkspaceButtonStyle.CreateOutline("Clear search", headerText, outline, "ClearConnectionSearch");
        clear.Click += (_, _) => search.Text = "";
        noMatch = new EmptyState(WorkspaceIcon.Search, "No connections match your search.", clear, captionText);
        SetBody(rows, AddButton("AddConnection"), search);
        search.TextChanged += (_, _) => Render();
        Render();
    }

    private Button AddButton(string name)
    {
        var add = WorkspaceButtonStyle.CreateOutline("Add connection", headerText, outline, name);
        add.Click += async (_, _) => await AddAsync();
        return add;
    }

    internal void ApplyTheme(TerminalTheme value)
    {
        theme = value;
        Background = Brush.Parse(theme.Background);
        headerText.Color = Color.Parse(theme.Text);
        captionText.Color = Color.Parse(theme.Muted);
        outline.Color = Color.Parse(theme.Border);
        Render();
    }

    internal IDisposable ReadingProfiles() =>
        Activity.Begin(profiles.Length == 0 ? "Reading connections…" : "Refreshing connections…");

    internal void SetProfiles(ConnectionProfile[] values, string? failure)
    {
        profiles = values;
        error = failure;
        Render();
    }

    private void Render()
    {
        rows.Children.Clear();
        ShowEmpty(null);
        if (error is not null)
        {
            rows.Children.Add(new TextBlock { Text = $"Connections could not be loaded: {error}", TextWrapping = TextWrapping.Wrap,
                Foreground = Brush.Parse(theme.Accent) });
            return;
        }
        var query = search.Text?.Trim() ?? "";
        var matches = profiles.Where(p => query.Length == 0 || p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            p.Host.Contains(query, StringComparison.OrdinalIgnoreCase) || p.Protocol.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
            (p.User?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)).ToArray();
        if (profiles.Length == 0) { ShowEmpty(noConnections); return; }
        if (matches.Length == 0) { ShowEmpty(noMatch); return; }
        foreach (var p in matches) rows.Children.Add(Row(p));
    }

    private Control Row(ConnectionProfile p)
    {
        var destination = new TextBlock { Text = $"{p.Protocol.ToString().ToUpperInvariant()}  ·  {p.Host}{(p.Port is null ? "" : $":{p.Port}")}" ,
            Foreground = Brush.Parse(theme.Muted) };
        var metadata = new StackPanel { Spacing = 5, Children = { new TextBlock { Text = p.Name, FontSize = 16,
            Foreground = Brush.Parse(theme.Text) }, destination } };
        if (p.User is not null) metadata.Children.Add(Info(p.User));
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var active = connecting.TryGetValue(p.Id, out var direction);
        Button Launch(string label, WorkspaceAxis? split)
        {
            var pending = p.Protocol == ConnectionProtocol.Rdp ? "Opening…" : "Starting SSH…";
            var caption = active && direction == split ? pending : label;
            var button = new Button { Content = caption, IsEnabled = !active, Margin = new Thickness(3) };
            AutomationProperties.SetName(button, $"{caption} · {p.Name}");
            button.Click += async (_, _) =>
            {
                if (!connecting.TryAdd(p.Id, split)) return;
                try
                {
                    Render();
                    await connect(p, split, null, null);
                }
                finally { connecting.Remove(p.Id); Render(); }
            };
            return button;
        }
        actions.Children.Add(Launch(p.Protocol == ConnectionProtocol.Rdp ? "Open in Remote Desktop" : "Connect", null));
        if (p.Protocol == ConnectionProtocol.Ssh)
        {
            actions.Children.Add(Launch("Split right", WorkspaceAxis.Horizontal));
            actions.Children.Add(Launch("Split down", WorkspaceAxis.Vertical));
        }
        var edit = new Button { Content = "Edit", Margin = new Thickness(3) }; edit.Click += async (_, _) => await EditAsync(p);
        var delete = new Button { Content = "Delete", Margin = new Thickness(3) }; delete.Click += async (_, _) => await DeleteAsync(p);
        var duplicate = new Button { Content = "Duplicate", Margin = new Thickness(3) };
        duplicate.Click += async (_, _) => await EditAsync(p, duplicate: true);
        actions.Children.Add(edit); actions.Children.Add(duplicate); actions.Children.Add(delete);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 2),
            Children = { metadata, actions } };
        Grid.SetColumn(actions, 1);
        return new Border { Padding = new Thickness(16), CornerRadius = new CornerRadius(0),
            BorderThickness = new Thickness(1), BorderBrush = Brush.Parse(theme.Border), Child = grid };
    }

    internal Task AddAsync() => EditAsync(null);

    private async Task EditAsync(ConnectionProfile? existing, bool duplicate = false)
    {
        var name = new TextBox { Text = duplicate ? $"{existing?.Name} (copy)" : existing?.Name ?? "", Watermark = "Name" };
        var protocol = new ComboBox { ItemsSource = new[] { "SSH", "RDP" }, SelectedIndex = existing?.Protocol == ConnectionProtocol.Rdp ? 1 : 0 };
        var host = new TextBox { Text = existing?.Host ?? "", Watermark = "Host or SSH alias" };
        var user = new TextBox { Text = existing?.User ?? "", Watermark = "Remote user (SSH only)" };
        var port = new TextBox { Text = existing?.Port?.ToString() ?? "", Watermark = "Port (optional)" };
        var validation = Info("");
        AutomationProperties.SetLiveSetting(validation, AutomationLiveSetting.Polite);
        validation.IsVisible = false;
        void SetError(string message) { validation.Text = message; validation.IsVisible = message.Length > 0; }
        void ProtocolChanged()
        {
            var ssh = protocol.SelectedIndex != 1;
            user.IsEnabled = ssh;
            if (!ssh) user.Text = "";
        }
        protocol.SelectionChanged += (_, _) => ProtocolChanged();
        ProtocolChanged();
        var form = new StackPanel { Spacing = 10, Width = 380, Children = { name, protocol, host, user, port } };
        var window = new Window { Title = existing is null || duplicate ? "Add connection" : "Edit connection", Width = 440, Height = 350,
            Background = Brush.Parse(theme.Surface), Foreground = Brush.Parse(theme.Text),
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new StackPanel { Margin = new Thickness(20), Spacing = 12,
                Children = { form, new TextBlock { Text = "Passwords and private keys stay with OpenSSH or Remote Desktop.", TextWrapping = TextWrapping.Wrap } } } };
        var save = WorkspaceButtonStyle.CreateThemed("Save", WorkspaceButtonVariant.Primary, theme);
        OperationButtonState.ReserveWidth(save, "Saving…");
        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, theme);
        var dialog = AlDialogHost.For((Window)VisualRoot!);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { cancel, save } };
        ((StackPanel)window.Content!).Children.Insert(1, validation);
        ((StackPanel)window.Content!).Children.Add(buttons);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => dialog.Close(window, false);
        save.Click += async (_, _) =>
        {
            save.IsEnabled = false;
            SetError("");
            if (!int.TryParse(port.Text, out var portValue) && !string.IsNullOrWhiteSpace(port.Text))
            { SetError("Port must be a number from 1 to 65535."); save.IsEnabled = true; return; }
            var isRdp = protocol.SelectedIndex == 1;
            var value = new ConnectionProfile(duplicate ? Guid.NewGuid() : existing?.Id ?? Guid.NewGuid(), name.Text?.Trim() ?? "",
                isRdp ? ConnectionProtocol.Rdp : ConnectionProtocol.Ssh, host.Text?.Trim() ?? "",
                isRdp || string.IsNullOrWhiteSpace(user.Text) ? null : user.Text.Trim(), string.IsNullOrWhiteSpace(port.Text) ? null : portValue);
            if (!value.IsValid()) { SetError("Enter a name and a valid host. SSH usernames and ports must be valid; RDP does not use a username."); save.IsEnabled = true; return; }
            try
            {
                using var progress = OperationButtonState.Begin(save, "Saving…");
                await Task.Run(() => { var store = ConnectionProfileStore.Open(); if (existing is null || duplicate) store.Create(value); else store.Update(existing, value); });
                dialog.Close(window, true); refresh();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            { SetError($"Could not save connection: {ex.Message}"); save.IsEnabled = true; }
        };
        await dialog.ShowAsync<bool>(window, theme, () => name.Focus());
    }

    private async Task DeleteAsync(ConnectionProfile profile)
    {
        var owner = (Window)VisualRoot!;
        var answer = await ConfirmationDialog.ShowAsync(owner, theme, "Delete connection?",
            $"Delete {profile.Name}? Running clients will continue.", "Delete", ConfirmationKind.Destructive);
        if (!answer) return;
        using var activity = Activity.Begin($"Deleting profile · {profile.Name}");
        try { await Task.Run(() => ConnectionProfileStore.Open().Delete(profile.Id, profile)); refresh(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        { SetProfiles(profiles, ex.Message); }
    }

    private TextBlock Info(string value) => new() { Text = value, Foreground = Brush.Parse(theme.Muted), TextWrapping = TextWrapping.Wrap };
}
