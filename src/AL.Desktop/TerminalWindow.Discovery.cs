using System.Text.Json;
using System.Runtime.InteropServices;
using AL.Discovery;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private bool discoveringCli;

    private async Task ChooseCliAsync()
    {
        if (discoveringCli || controller.Busy || !controller.Connected) return;
        discoveringCli = true;
        try
        {
            var candidate = await PickCliAsync();
            if (candidate is null) return;
            controller.SetMessage("Reading executable identity…");
            var snapshot = await Task.Run(() => CliDiscovery.PrepareApproval(candidate, PathEntries(), PathExtensions()));
            if (snapshot is null)
            {
                controller.SetMessage("The executable is unavailable or changed. Discover it again.");
                return;
            }
            if (closing) return;
            var launch = await ReviewCliAsync(snapshot);
            if (launch is null)
            {
                controller.SetMessage("CLI launch cancelled.");
                return;
            }
            var approval = await Task.Run(() => CliDiscovery.Approve(snapshot, PathEntries(), PathExtensions()));
            if (approval is null)
            {
                controller.SetMessage("The executable or its provenance changed. Review it again.");
                return;
            }
            if (!closing && controller.Connected && !controller.Busy)
                await controller.CreateCliAsync(approval, launch.Arguments, launch.WorkingDirectory, terminal.GridSize, preferredDomain);
        }
        catch (Exception failure)
        {
            controller.SetMessage($"CLI discovery or launch failed. {failure.Message}");
        }
        finally
        {
            discoveringCli = false;
            if (!closing && !alcPanel.IsVisible) terminal.Focus();
        }
    }

    private async Task<CliCandidate?> PickCliAsync()
    {
        var choices = new ListBox { Name = "CliCandidates" };
        AutomationProperties.SetName(choices, "Discovered command-line tools");
        var status = CliText("Scanning PATH…", Muted);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;
        var browse = ActionButton("Browse…");
        browse.Name = "BrowseCliExecutable";
        var review = ActionButton("Review launch");
        review.Name = "ReviewCliLaunch";
        review.IsDefault = true;
        review.IsEnabled = false;
        var actions = CliActions(browse, cancel, review);
        var content = new Grid
        {
            Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto,Auto"), RowSpacing = 10,
            Children = { choices, status, actions }
        };
        Grid.SetRow(status, 1);
        Grid.SetRow(actions, 2);
        var dialog = CliDialog("Discover command-line tools", 650, content);
        dialog.Height = 410;
        var entries = new List<CliCandidate>();

        void Add(CliCandidate entry)
        {
            entries.Add(entry);
            var source = entry.Source == CliSource.Manual
                ? "Manually selected"
                : $"PATH {(entry.PathIndex ?? 0) + 1} · PATHEXT {(entry.ExtensionIndex ?? 0) + 1}";
            var kind = entry.FileKind switch
            {
                CliFileKind.Wrapper => "Wrapper",
                CliFileKind.ReparseAlias => "Alias or redirected path",
                _ => "Executable"
            };
            choices.Items.Add(CliText($"{entry.DisplayName} · {source} · {kind}\n{entry.FullPath}", Text));
        }

        dialog.Opened += async (_, _) =>
        {
            browse.IsEnabled = false;
            var found = await Task.Run(() => CliDiscovery.Scan(PathEntries(), PathExtensions()));
            if (!dialog.IsVisible) return;
            foreach (var entry in found) Add(entry);
            status.Text = found.Count == 0 ? "No supported CLI files found on PATH." : "";
            browse.IsEnabled = dialog.StorageProvider.CanOpen;
            if (found.Count > 0) choices.SelectedIndex = 0;
            choices.Focus();
        };
        choices.SelectionChanged += (_, _) =>
        {
            if (choices.SelectedIndex < 0)
            {
                review.IsEnabled = false;
                return;
            }
            var entry = entries[choices.SelectedIndex];
            review.IsEnabled = entry.CanRequestApproval;
            status.Text = entry.CanRequestApproval ? "" : "Wrappers and redirected paths are listed for inspection.";
        };
        browse.Click += async (_, _) =>
        {
            IReadOnlyList<IStorageFile> files;
            try
            {
                files = await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose a command-line executable",
                    AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("Command-line files") { Patterns = ["*.exe", "*.com", "*.cmd", "*.bat", "*.ps1"] }]
                });
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or NotSupportedException or COMException)
            {
                if (dialog.IsVisible) status.Text = "The executable picker could not open.";
                return;
            }
            if (files.Count == 0) return;
            using var file = files[0];
            if (!dialog.IsVisible) return;
            var path = file.TryGetLocalPath();
            var manual = path is null ? null : await Task.Run(() => CliDiscovery.ManualCandidate("generic", path));
            if (!dialog.IsVisible) return;
            if (manual is null)
            {
                status.Text = "Choose a supported local executable or wrapper.";
                return;
            }
            var index = entries.IndexOf(manual);
            if (index < 0)
            {
                index = entries.Count;
                Add(manual);
            }
            choices.SelectedIndex = index;
        };
        cancel.Click += (_, _) => dialog.Close();
        review.Click += (_, _) =>
        {
            if (choices.SelectedIndex >= 0 && entries[choices.SelectedIndex] is { CanRequestApproval: true } selected)
                dialog.Close(selected);
        };
        return await dialog.ShowDialog<CliCandidate?>(this);
    }

    internal async Task<CliLaunchInput?> ReviewCliAsync(CliApprovalSnapshot snapshot, SessionRecoveryProfile? recovery = null)
    {
        var executable = new TextBox { Text = snapshot.Candidate.FullPath, IsReadOnly = true };
        AutomationProperties.SetName(executable, "Executable path");
        var digest = new TextBox { Text = snapshot.Identity.Sha256, IsReadOnly = true };
        AutomationProperties.SetName(digest, "SHA-256 fingerprint");
        var directory = new TextBox
        {
            Name = "CliWorkingDirectory", Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        AutomationProperties.SetName(directory, "Working directory");
        var arguments = new TextBox { Name = "CliArguments", Text = "[]", AcceptsReturn = true, MinHeight = 48, MaxHeight = 120 };
        AutomationProperties.SetName(arguments, "Arguments as a JSON array");
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;
        var approve = ActionButton("Approve and launch");
        approve.Name = "ApproveAndLaunchCli";
        var status = CliText("", Muted);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 6,
            Children =
            {
                CliText("Executable", Text), executable,
                CliText("SHA-256 fingerprint", Text), digest,
                CliText($"{snapshot.Identity.Size:N0} bytes · Last modified {snapshot.Identity.LastWriteUtc:yyyy-MM-dd HH:mm:ss} UTC", Muted),
                CliText("Working directory", Text), directory,
                CliText("Arguments as a JSON array", Text), arguments,
                status, CliActions(cancel, approve)
            }
        };
        var verifiedContext = new CheckBox { Name = "ConfirmRecoveryContext", Foreground = Text };
        if (recovery is not null)
        {
            verifiedContext.Content = recovery.Tool == "ssh" ? "I checked this SSH destination and configuration." :
                "I checked the active CLI account and project.";
            approve.IsEnabled = false;
            verifiedContext.IsCheckedChanged += (_, _) => approve.IsEnabled = verifiedContext.IsChecked == true;
            content.Children.Insert(content.Children.Count - 1, verifiedContext);
            directory.Text = recovery.Folder;
            directory.IsReadOnly = arguments.IsReadOnly = true;
            arguments.Text = "[" + string.Join(", ", recovery.Arguments().Select(value => "\"" + value + "\"")) + "]";
            content.Children.Insert(0, CliText(recovery.Tool == "ssh"
                ? "Open a new SSH connection. Check the alias and your local SSH configuration."
                : recovery.Reference.Length == 0
                ? "Choose a conversation in the CLI after launch. Check the account and project before continuing."
                : "Confirm the current CLI account and project before requesting this conversation. The provider verifies access.", Accent));
        }
        var dialog = CliDialog("Approve CLI launch", 590, content);
        dialog.SizeToContent = SizeToContent.Height;
        cancel.Click += (_, _) => dialog.Close();
        approve.Click += (_, _) =>
        {
            var path = directory.Text;
            if (path is not { Length: >= 3 } || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
                path[2] is not ('\\' or '/') || path.Any(char.IsControl))
            {
                status.Text = "Enter an absolute local working directory.";
                return;
            }
            if (ReadCliArguments(arguments.Text) is not { } parsed)
            {
                status.Text = "Enter arguments as a JSON array of strings without control characters.";
                return;
            }
            if (recovery is not null && (verifiedContext.IsChecked != true || path != recovery.Folder || !parsed.SequenceEqual(recovery.Arguments())))
            {
                status.Text = "The recovery request changed. Cancel and review it again.";
                return;
            }
            dialog.Close(new CliLaunchInput(path, parsed));
        };
        dialog.Opened += (_, _) => directory.Focus();
        return await dialog.ShowDialog<CliLaunchInput?>(this);
    }

    private static string[]? ReadCliArguments(string? source)
    {
        if (source is null || source.Length > 16384) return null;
        try
        {
            using var json = JsonDocument.Parse(source);
            if (json.RootElement.ValueKind != JsonValueKind.Array) return null;
            var result = new List<string>();
            foreach (var item in json.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } text || text.Any(char.IsControl))
                    return null;
                result.Add(text);
            }
            return result.ToArray();
        }
        catch (Exception failure) when (failure is JsonException or InvalidOperationException) { return null; }
    }

    private Window CliDialog(string title, double width, Control content) => new()
    {
        Title = title, Width = width, CanResize = false, ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        RequestedThemeVariant = RequestedThemeVariant, Background = Surface, Content = content
    };

    private static TextBlock CliText(string text, IBrush brush) => new()
    {
        Text = text, Foreground = brush, TextWrapping = TextWrapping.Wrap
    };

    private static StackPanel CliActions(params Button[] buttons)
    {
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8
        };
        actions.Children.AddRange(buttons);
        return actions;
    }

    private static string[] PathEntries() => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
    private static string[] PathExtensions() => (Environment.GetEnvironmentVariable("PATHEXT") ?? "").Split(Path.PathSeparator);
    internal sealed record CliLaunchInput(string WorkingDirectory, string[] Arguments);
}
