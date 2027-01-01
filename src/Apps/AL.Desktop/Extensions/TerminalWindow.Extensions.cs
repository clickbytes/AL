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
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ExtensionPresenter? extensionPresenter;
    private ExtensionPresenter Extensions => extensionPresenter ??= new(extensionHost);
    private IReadOnlyList<ExtensionPackage> registeredExtensions => Extensions.Packages;

    // The window's own connection never types, so an extension binds to the terminal of the active pane.
    private SessionExtensionBinding? CaptureActiveTarget() => ActiveController.CaptureExtensionTarget();

    private async Task ChooseExtensionsAsync()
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
        var openProvider = ActionButton("Approve and open provider screen");
        openProvider.Name = "OpenExtensionProviderTab";
        var providerActions = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                ExtensionText("Terminal providers", Text),
                ExtensionText($"Limit group · {LimitGroups.Label(preferredDomain)}", Text),
                providers, openProvider
            }
        };
        var metadata = ExtensionText("", Text);
        var grants = new StackPanel { Spacing = 2 };
        var result = ExtensionText("", Text);
        result.Name = "ExtensionResult";
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        var activity = new BusyIndicator(Accent) { Name = "ExtensionActivity" };
        var register = ActionButton("Register folder…");
        WorkspaceButtonStyle.SetIcon(register, WorkspaceIcon.FolderOpen);
        register.Name = "RegisterExtension";
        var start = ActionButton("Approve and start", WorkspaceButtonVariant.Primary);
        start.Name = "StartExtension";
        var run = ActionButton("Run operation");
        WorkspaceButtonStyle.SetIcon(run, WorkspaceIcon.Play);
        run.Name = "RunExtensionOperation";
        var stop = ActionButton("Stop");
        WorkspaceButtonStyle.SetIcon(stop, WorkspaceIcon.Stop);
        stop.Name = "StopExtension";
        var remove = ActionButton("Remove");
        WorkspaceButtonStyle.SetIcon(remove, WorkspaceIcon.Trash);
        remove.Name = "RemoveExtension";
        var close = ActionButton("Close");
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
        var screen = Screens.ScreenFromWindow(this);
        var dialog = new Window
        {
            Title = "Extensions", Width = 690,
            Height = screen is null ? 470 : Math.Clamp(screen.WorkingArea.Height / screen.Scaling - 60, 260, 470),
            CanResize = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant, Background = Surface, Content = content
        };
        using var lifetime = new CancellationTokenSource();
        ExtensionCapability[] declared = [];
        ExtensionCapability[] declaredProviders = [];
        SessionExtensionBinding? approvalTarget = null;
        var presenter = Extensions;
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        ExtensionPackage? Selected()
        {
            var index = packages.SelectedIndex;
            return index >= 0 && index < registeredExtensions.Count ? registeredExtensions[index] : null;
        }

        void CheckState()
        {
            var selected = Selected();
            var state = presenter.Present(selected, declared.Length > 0, declaredProviders.Length > 0,
                CaptureActiveTarget);
            if (state.WorkerLost && (result.Text is null or "" or "Worker started."))
                result.Text = "The extension worker stopped unexpectedly.";
            var busy = presenter.Busy;
            var active = state.Active;
            approvalTarget = state.Target;
            register.IsEnabled = !busy && StorageProvider.CanPickFolder;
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
            openProvider.IsEnabled = !busy && controller.Connected && !controller.Busy &&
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
                grants.Children.Add(ExtensionText("Grant permissions for the next start or provider screen", Text));
                foreach (var permission in permissions)
                    grants.Children.Add(new CheckBox { Content = permission });
            }
            CheckState();
        }

        void ShowPackages(int selected)
        {
            packages.ItemsSource = registeredExtensions.Select(package =>
                $"{package.Registration.Name} {package.Registration.Version}").ToArray();
            packages.SelectedIndex = selected;
            SelectPackage();
        }

        async Task PerformAsync(string? progress, Func<CancellationToken, Task> action, bool bounded = true)
        {
            if (closing || !Dialogs.Contains(dialog) || presenter.Busy) return;
            result.Text = "";
            using var pending = progress is null ? null : activity.Begin(progress);
            var error = await presenter.PerformAsync(action, lifetime.Token, CheckState, bounded);
            if (closing || !Dialogs.Contains(dialog)) return;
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
            ShowPackages(registeredExtensions.Count == 0 ? -1 : 0);
            refresh.Start();
            if (registeredExtensions.Count == 0) register.Focus();
            else packages.Focus();
        }
        register.Click += async (_, _) => await PerformAsync(null, async token =>
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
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
            ShowPackages(registeredExtensions.Count - 1);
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
            var domain = preferredDomain;
            await PerformAsync($"Opening provider · {provider.Id}", async token =>
            {
                if (!controller.Connected || controller.Busy || provider.Permission is null)
                {
                    result.Text = "Provider unavailable. Check the session host and permissions.";
                    return;
                }
                var refusal = "The provider could not be opened.";
                var session = await OpenScreenAsync(
                    PaneStart.Provider(package, provider.Id, permissions, domain, StartingGrid),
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
            ShowPackages(registeredExtensions.Count == 0 ? -1 : 0);
            result.Text = "Registration removed.";
        };
        close.Click += (_, _) => Dialogs.Close(dialog);
        try { await Dialogs.ShowAsync<bool>(dialog, Opened); }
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
