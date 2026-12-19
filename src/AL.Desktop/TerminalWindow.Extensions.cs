using System.Text;
using AL.Extensions;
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
    private readonly List<ExtensionPackage> registeredExtensions = [];
    private readonly HashSet<string> faultedExtensions = new(StringComparer.Ordinal);
    private ExtensionPackage? runningExtension;

    private async Task ChooseExtensionsAsync()
    {
        var packages = new ListBox { Name = "ExtensionPackages" };
        AutomationProperties.SetName(packages, "Registered extensions");
        var operations = new ComboBox { Name = "ExtensionOperations", HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(operations, "Declared extension operation");
        var providers = new ComboBox
        {
            Name = "ExtensionSessionProviders", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = "Choose a session provider"
        };
        AutomationProperties.SetName(providers, "Declared session provider");
        var openProvider = ActionButton("Approve and open provider tab");
        openProvider.Name = "OpenExtensionProviderTab";
        var providerActions = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                ExtensionText("Session providers", Text),
                ExtensionText($"Admission domain · {preferredDomain ?? "Automatic (local)"}", Text),
                providers, openProvider
            }
        };
        var metadata = ExtensionText("", Text);
        var grants = new StackPanel { Spacing = 2 };
        var result = ExtensionText("", Text);
        result.Name = "ExtensionResult";
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        var register = ActionButton("Register folder…");
        register.Name = "RegisterExtension";
        var start = ActionButton("Approve and start");
        start.Name = "StartExtension";
        var run = ActionButton("Run operation");
        run.Name = "RunExtensionOperation";
        var stop = ActionButton("Stop");
        stop.Name = "StopExtension";
        var remove = ActionButton("Remove");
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
            Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 10,
            Children = { body, controls }
        };
        Grid.SetRow(controls, 1);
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
        var busy = false;
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        ExtensionPackage? Selected()
        {
            var index = packages.SelectedIndex;
            return index >= 0 && index < registeredExtensions.Count ? registeredExtensions[index] : null;
        }

        void CheckState()
        {
            if (!busy && !extensionHost.Active && runningExtension is { } lost)
            {
                faultedExtensions.Add(lost.Registration.Id);
                runningExtension = null;
                if (result.Text is null or "" or "Worker started.")
                    result.Text = "The extension worker stopped unexpectedly.";
            }
            var selected = Selected();
            var active = selected is not null && extensionHost.Active && ReferenceEquals(selected, runningExtension);
            var faulted = selected is not null && faultedExtensions.Contains(selected.Registration.Id);
            var perSession = selected?.Registration.Placement == ExtensionPlacementKind.PerSession;
            approvalTarget = perSession && !active ? controller.CaptureExtensionTarget() : null;
            register.IsEnabled = !busy && dialog.StorageProvider.CanPickFolder;
            packages.IsEnabled = !busy;
            grants.IsEnabled = !busy && selected is not null && (!active || declaredProviders.Length > 0);
            operations.IsEnabled = !busy && active;
            start.IsEnabled = !busy && selected is not null && !extensionHost.Active &&
                declared.Length > 0 && (!perSession || approvalTarget is not null);
            start.Content = faulted ? "Approve and recover" : "Approve and start";
            remove.IsEnabled = !busy && selected is not null && !active;
            stop.IsEnabled = !busy && active;
            run.IsEnabled = !busy && active && extensionHost.CanInvoke && operations.SelectedIndex >= 0;
            providerActions.IsVisible = declaredProviders.Length > 0;
            providers.IsEnabled = !busy;
            var providerIndex = providers.SelectedIndex;
            openProvider.IsEnabled = !busy && controller.Connected && !controller.Busy &&
                providerIndex >= 0 && providerIndex < declaredProviders.Length && declaredProviders[providerIndex].Permission is not null;
            if (selected is null)
            {
                metadata.Text = "Register a local package folder to inspect its manifest.";
                return;
            }
            var info = selected.Registration;
            var targetUnavailable = active && !extensionHost.CanInvoke;
            var state = targetUnavailable ? "Approval needs review" :
                active ? $"Running · PID {extensionHost.ProcessId}" : faulted ? "Faulted" : "Dormant";
            var placement = declared.Length == 0 && declaredProviders.Length > 0 ? "Placement · New terminal tab" :
                PlacementDescription(perSession, active ? extensionHost.SessionBinding : approvalTarget, targetUnavailable);
            metadata.Text = $"{info.Name} {info.Version} · {state}\n{info.Id} · {info.RuntimeId}\n" +
                $"{placement}\n" +
                $"Executable: {info.ExecutablePath}\nSHA-256: {selected.ExecutableSha256}\n" +
                $"Requested limits: {info.RequestedLimits.CpuBasisPoints / 100.0:0.##}% CPU · " +
                $"{info.RequestedLimits.MemoryBytes:N0} bytes · {info.RequestedLimits.Processes} processes\n" +
                (info.Capabilities.Count == 0 ? "No capabilities declared."
                    : string.Join("\n", info.Capabilities.Select(item => $"{item.Id} · {item.Kind} {item.Operation}")));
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
                grants.Children.Add(ExtensionText("Grant permissions for the next start or provider tab", Text));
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

        async Task PerformAsync(Func<CancellationToken, Task> action, bool bounded = true)
        {
            if (busy) return;
            busy = true;
            CheckState();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            if (bounded) timeout.CancelAfter(TimeSpan.FromSeconds(15));
            try { await action(timeout.Token); }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (OperationCanceledException) { result.Text = "The operation timed out."; }
            catch (Exception failure) { result.Text = ExtensionOutput(failure.Message); }
            finally
            {
                busy = false;
                if (dialog.IsVisible) CheckState();
            }
        }

        HashSet<string> ApprovedPermissions() => grants.Children.OfType<CheckBox>().Where(box => box.IsChecked == true)
            .Select(box => (string)box.Content!).ToHashSet(StringComparer.Ordinal);

        packages.SelectionChanged += (_, _) => SelectPackage();
        operations.SelectionChanged += (_, _) => CheckState();
        providers.SelectionChanged += (_, _) => CheckState();
        refresh.Tick += (_, _) => CheckState();
        dialog.Opened += (_, _) =>
        {
            ShowPackages(registeredExtensions.Count == 0 ? -1 : 0);
            refresh.Start();
            if (registeredExtensions.Count == 0) register.Focus();
            else packages.Focus();
        };
        dialog.Closed += (_, _) => { refresh.Stop(); lifetime.Cancel(); };
        register.Click += async (_, _) => await PerformAsync(async token =>
        {
            var folders = await dialog.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose an extension package folder", AllowMultiple = false
            });
            if (folders.Count == 0) return;
            using var folder = folders[0];
            var root = folder.TryGetLocalPath() ?? throw new InvalidOperationException("Choose a local package folder.");
            var package = await Task.Run(() => ExtensionHostService.Register(root), token);
            if (token.IsCancellationRequested) return;
            if (registeredExtensions.Any(old => old.Registration.Id == package.Registration.Id))
                throw new InvalidOperationException("An extension with this ID is already registered.");
            registeredExtensions.Add(package);
            ShowPackages(registeredExtensions.Count - 1);
            result.Text = "Package registered. Approval is required to start it.";
        }, bounded: false);
        start.Click += async (_, _) =>
        {
            if (!start.IsEnabled || Selected() is not { } package) return;
            var target = approvalTarget;
            var permissions = ApprovedPermissions();
            await PerformAsync(async token =>
            {
                try
                {
                    await extensionHost.StartAsync(package, permissions, target, token);
                    runningExtension = package;
                    faultedExtensions.Remove(package.Registration.Id);
                    result.Text = "Worker started.";
                }
                catch (InvalidOperationException failure) when (failure.Message == "extension_restart_backoff")
                {
                    result.Text = "The worker is cooling down. Try starting it again shortly.";
                }
                catch
                {
                    faultedExtensions.Add(package.Registration.Id);
                    throw;
                }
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
            await PerformAsync(async _ =>
            {
                var session = await controller.CreateExtensionSessionAsync(package, provider.Id, permissions, terminal.GridSize, domain);
                result.Text = session is null ? controller.Message : $"Opened {provider.Id} in a new tab · PID {session.ProcessId}.";
            }, bounded: false);
        };
        run.Click += async (_, _) =>
        {
            if (!run.IsEnabled || operations.SelectedIndex < 0) return;
            var operation = declared[operations.SelectedIndex];
            await PerformAsync(async token =>
            {
                var response = await extensionHost.InvokeAsync(operation.Id, "{}"u8.ToArray(), token);
                result.Text = "Worker response\n" + ExtensionOutput(Encoding.UTF8.GetString(response.AsSpan(0, Math.Min(response.Length, 2048))));
            });
        };
        stop.Click += async (_, _) =>
        {
            if (!stop.IsEnabled) return;
            await PerformAsync(async token =>
            {
                await extensionHost.StopAsync(token);
                runningExtension = null;
                result.Text = "Worker stopped.";
            });
        };
        remove.Click += (_, _) =>
        {
            if (!remove.IsEnabled || Selected() is not { } selected) return;
            registeredExtensions.Remove(selected);
            faultedExtensions.Remove(selected.Registration.Id);
            ShowPackages(registeredExtensions.Count == 0 ? -1 : 0);
            result.Text = "Registration removed.";
        };
        close.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(this);
        if (!closing) terminal.Focus();
    }

    private static TextBlock ExtensionText(string text, IBrush brush) => new()
    {
        Text = text, Foreground = brush, TextWrapping = TextWrapping.Wrap
    };

    private static string PlacementDescription(bool perSession, SessionExtensionBinding? target, bool unavailable)
    {
        if (!perSession) return "Placement · Shared worker";
        if (target is null) return "Placement · Per session\nTake control of the foreground session before approval.";
        var description = $"Placement · Per session\nTarget · {ShellName(target.Shell)} · PID {target.ProcessId} · Lease {target.Target.Epoch}";
        return unavailable ? description + "\nThe approved tab or writer changed. Stop before approving another target." : description;
    }

    private static string ExtensionOutput(string text) => new(text.Take(2048)
        .Select(character => char.IsControl(character) && character is not ('\n' or '\t') ? ' ' : character).ToArray());
}
