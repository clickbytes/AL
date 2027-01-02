using System.Text;
using AL.Extensions;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class ExtensionDialog(
    ExtensionPresenter presenter, IDialogs dialogs, ThemeBrushes brushes, IWindowLife life, IActivePane activePane,
    SessionController controller, IScreenOpener opener, LaunchDefaults defaults)
{
    internal async Task ShowAsync(double height, ThemeVariant? variant)
    {
        if (!PreviewFeatures.ExtensionsEnabled) return;
        var packages = new ListBox { Name = "ExtensionPackages" };
        AutomationProperties.SetName(packages, "Registered extensions");
        var operations = new ComboBox { Name = "ExtensionOperations", HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(operations, "Declared extension operation");
        var providers = new ComboBox
        {
            Name = "ExtensionSessionProviders", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = "Choose a terminal provider"
        };
        AutomationProperties.SetName(providers, "Declared terminal provider");
        var openProvider = WorkspaceButtonStyle.CreateAction("Approve and open provider screen", WorkspaceButtonVariant.Secondary);
        openProvider.Name = "OpenExtensionProviderTab";
        var providerActions = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                ExtensionText("Terminal providers", brushes.Text),
                ExtensionText($"Limit group · {LimitGroups.Label(defaults.Domain)}", brushes.Text),
                providers, openProvider
            }
        };
        var metadata = ExtensionText("", brushes.Text);
        var grants = new StackPanel { Spacing = 2 };
        var result = ExtensionText("", brushes.Text);
        result.Name = "ExtensionResult";
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        var activity = new BusyIndicator(brushes.Accent) { Name = "ExtensionActivity" };
        var register = WorkspaceButtonStyle.CreateAction("Register folder…", WorkspaceButtonVariant.Secondary);
        WorkspaceButtonStyle.SetIcon(register, WorkspaceIcon.FolderOpen);
        register.Name = "RegisterExtension";
        var start = WorkspaceButtonStyle.CreateAction("Approve and start", WorkspaceButtonVariant.Primary);
        start.Name = "StartExtension";
        var run = WorkspaceButtonStyle.CreateAction("Run operation", WorkspaceButtonVariant.Secondary);
        WorkspaceButtonStyle.SetIcon(run, WorkspaceIcon.Play);
        run.Name = "RunExtensionOperation";
        var stop = WorkspaceButtonStyle.CreateAction("Stop", WorkspaceButtonVariant.Secondary);
        WorkspaceButtonStyle.SetIcon(stop, WorkspaceIcon.Stop);
        stop.Name = "StopExtension";
        var remove = WorkspaceButtonStyle.CreateAction("Remove", WorkspaceButtonVariant.Secondary);
        WorkspaceButtonStyle.SetIcon(remove, WorkspaceIcon.Trash);
        remove.Name = "RemoveExtension";
        var close = WorkspaceButtonStyle.CreateAction("Close", WorkspaceButtonVariant.Secondary);
        close.IsCancel = true;
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { register, start, run, stop, remove, close }
        };
        var details = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel { Spacing = 8, Children = { metadata, grants, operations, providerActions, result } }
        };
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,2*"), ColumnSpacing = 14, Children = { packages, details } };
        Grid.SetColumn(details, 1);
        var content = new Grid
        {
            Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto,Auto"), RowSpacing = 6,
            Children = { body, activity, controls }
        };
        Grid.SetRow(activity, 1);
        Grid.SetRow(controls, 2);
        var dialog = new Window
        {
            Title = "Extensions", Width = 690,
            Height = height,
            CanResize = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = variant, Background = brushes.Surface, Content = content
        };
        using var lifetime = new CancellationTokenSource();
        ExtensionCapability[] declared = [];
        ExtensionCapability[] declaredProviders = [];
        SessionExtensionBinding? approvalTarget = null;
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        ExtensionPackage? Selected()
        {
            var index = packages.SelectedIndex;
            return index >= 0 && index < presenter.Packages.Count ? presenter.Packages[index] : null;
        }

        void CheckState()
        {
            var selected = Selected();
            var state = presenter.Present(selected, declared.Length > 0, declaredProviders.Length > 0,
                () => activePane.Controller.CaptureExtensionTarget());
            if (state.WorkerLost && (result.Text is null or "" or "Worker started."))
                result.Text = "The extension worker stopped unexpectedly.";
            var busy = presenter.Busy;
            var active = state.Active;
            approvalTarget = state.Target;
            var enabled = PreviewFeatures.ExtensionsEnabled;
            register.IsEnabled = enabled && !busy && dialogs.Storage.CanPickFolder;
            packages.IsEnabled = !busy;
            grants.IsEnabled = !busy && selected is not null && (!active || declaredProviders.Length > 0);
            operations.IsEnabled = !busy && active;
            start.IsEnabled = state.CanStart;
            start.Content = state.Faulted ? "Approve and recover" : "Approve and start";
            remove.IsEnabled = !busy && selected is not null && !active;
            stop.IsEnabled = !busy && active;
            run.IsEnabled = state.CanInvoke && operations.SelectedIndex >= 0 && operations.SelectedIndex < declared.Length;
            providerActions.IsVisible = declaredProviders.Length > 0;
            providers.IsEnabled = !busy;
            var providerIndex = providers.SelectedIndex;
            openProvider.IsEnabled = enabled && !busy && controller.Connected && !controller.Busy &&
                providerIndex >= 0 && providerIndex < declaredProviders.Length && declaredProviders[providerIndex].Permission is not null;
            metadata.Text = state.Metadata;
        }

        void SelectPackage()
        {
            grants.Children.Clear();
            result.Text = "";
            var info = Selected()?.Registration;
            declared = info?.Capabilities.Where(item => item.Operation is not null &&
                item.Kind is ExtensionCapabilityKind.Command or ExtensionCapabilityKind.Query).ToArray() ?? [];
            declaredProviders = info?.Capabilities.Where(item => item.Kind == ExtensionCapabilityKind.SessionProvider).ToArray() ?? [];
            operations.ItemsSource = declared.Select(item => $"{item.Id} · {item.Operation}").ToArray();
            operations.IsVisible = declared.Length > 0;
            operations.SelectedIndex = declared.Length > 0 ? 0 : -1;
            providers.ItemsSource = declaredProviders.Select(item => item.Permission is { } permission
                ? $"{item.Id} · {permission}" : $"{item.Id} · Missing required permission").ToArray();
            providers.SelectedIndex = -1;
            if (info?.RequestedPermissions is { Count: > 0 } permissions)
            {
                grants.Children.Add(ExtensionText("Grant permissions for the next start or provider screen", brushes.Text));
                foreach (var permission in permissions)
                    grants.Children.Add(new CheckBox { Content = permission });
            }
            CheckState();
        }

        void ShowPackages(int selected)
        {
            packages.ItemsSource = presenter.Packages.Select(package =>
                $"{package.Registration.Name} {package.Registration.Version}").ToArray();
            packages.SelectedIndex = selected;
            SelectPackage();
        }

        async Task PerformAsync(string? progress, Func<CancellationToken, Task> action, bool bounded = true)
        {
            if (life.Ending || !dialogs.Contains(dialog) || presenter.Busy) return;
            result.Text = "";
            using var pending = progress is null ? null : activity.Begin(progress);
            var error = await presenter.PerformAsync(action, lifetime.Token, CheckState, bounded);
            if (life.Ending || !dialogs.Contains(dialog)) return;
            if (error is not null) result.Text = ExtensionOutput(error);
            CheckState();
        }

        HashSet<string> ApprovedPermissions() => grants.Children.OfType<CheckBox>().Where(box => box.IsChecked == true)
            .Select(box => (string)box.Content!).ToHashSet(StringComparer.Ordinal);

        packages.SelectionChanged += (_, _) => SelectPackage();
        operations.SelectionChanged += (_, _) => CheckState();
        providers.SelectionChanged += (_, _) => CheckState();
        refresh.Tick += (_, _) => CheckState();
        void Opened()
        {
            ShowPackages(presenter.Packages.Count == 0 ? -1 : 0);
            refresh.Start();
            if (presenter.Packages.Count == 0) register.Focus();
            else packages.Focus();
        }
        register.Click += async (_, _) => await PerformAsync(null, async token =>
        {
            var folders = await dialogs.Storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose an extension package folder", AllowMultiple = false
            });
            if (folders.Count == 0) return;
            using var folder = folders[0];
            token.ThrowIfCancellationRequested();
            var root = folder.TryGetLocalPath() ?? throw new InvalidOperationException("Choose a local package folder.");
            using var pending = activity.Begin("Registering extension…");
            await presenter.RegisterAsync(root, token);
            if (token.IsCancellationRequested) return;
            ShowPackages(presenter.Packages.Count - 1);
            result.Text = "Package registered. Approval is required to start it.";
        }, bounded: false);
        start.Click += async (_, _) =>
        {
            if (!start.IsEnabled || Selected() is not { } package) return;
            var target = approvalTarget;
            var permissions = ApprovedPermissions();
            await PerformAsync($"Starting worker · {package.Registration.Name}", async token =>
            {
                await presenter.StartAsync(package, permissions, target, token);
                if (!token.IsCancellationRequested) result.Text = "Worker started.";
            });
        };
        openProvider.Click += async (_, _) =>
        {
            var index = providers.SelectedIndex;
            if (!openProvider.IsEnabled || Selected() is not { } package ||
                index < 0 || index >= declaredProviders.Length) return;
            var provider = declaredProviders[index];
            var permissions = ApprovedPermissions();
            var domain = defaults.Domain;
            await PerformAsync($"Opening provider · {provider.Id}", async token =>
            {
                ExtensionHostService.RequireEnabled();
                if (!controller.Connected || controller.Busy || provider.Permission is null)
                {
                    result.Text = "Provider unavailable. Check the session host and permissions.";
                    return;
                }
                var refusal = "The provider could not be opened.";
                var session = await opener.OpenAsync(
                    PaneStart.Provider(package, provider.Id, permissions, domain, opener.StartingGrid),
                    notStarted: said => refusal = said);
                if (token.IsCancellationRequested) return;
                result.Text = session is null ? refusal : $"Opened {provider.Id} in a new screen.";
            }, bounded: false);
        };
        run.Click += async (_, _) =>
        {
            if (!run.IsEnabled || Selected() is not { } package ||
                operations.SelectedIndex < 0 || operations.SelectedIndex >= declared.Length) return;
            var operation = declared[operations.SelectedIndex];
            await PerformAsync($"Waiting for result · {operation.Id}", async token =>
            {
                var response = await presenter.InvokeAsync(package, operation, token);
                if (token.IsCancellationRequested) return;
                result.Text = "Worker response\n" + ExtensionOutput(Encoding.UTF8.GetString(response.AsSpan(0, Math.Min(response.Length, 2048))));
            });
        };
        stop.Click += async (_, _) =>
        {
            if (!stop.IsEnabled || Selected() is not { } package) return;
            await PerformAsync($"Stopping worker · {package.Registration.Name}", async token =>
            {
                await presenter.StopAsync(package, token);
                if (token.IsCancellationRequested) return;
                result.Text = "Worker stopped.";
            });
        };
        remove.Click += (_, _) =>
        {
            if (!remove.IsEnabled || Selected() is not { } selected) return;
            if (!presenter.Remove(selected)) return;
            ShowPackages(presenter.Packages.Count == 0 ? -1 : 0);
            result.Text = "Registration removed.";
        };
        close.Click += (_, _) => dialogs.Close(dialog);
        try { await dialogs.ShowAsync<bool>(dialog, Opened); }
        finally
        {
            refresh.Stop();
            lifetime.Cancel();
        }
    }

    private static TextBlock ExtensionText(string text, IBrush brush) => new()
    {
        Text = text, Foreground = brush, TextWrapping = TextWrapping.Wrap
    };

    private static string ExtensionOutput(string text) => new(text.Take(2048)
        .Select(character => char.IsControl(character) && character is not ('\n' or '\t') ? ' ' : character).ToArray());
}
