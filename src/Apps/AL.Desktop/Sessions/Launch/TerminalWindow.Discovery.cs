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
    private readonly DiscoveryController discovery = new();
    private bool discoveringCli
    {
        get => discovery.Busy;
        set => discovery.Busy = value;
    }

    private async Task ChooseCliAsync()
    {
        if (closing || controller.Busy || !controller.Connected || discoveringCli) return;
        var generation = controller.Generation;
        bool CurrentHost() => !closing && controller.Connected && controller.Generation == generation;
        await discovery.RunAsync(PickCliAsync, snapshot => ReviewCliAsync(snapshot), CurrentHost,
            (approval, launch) => controller.Busy ? Task.CompletedTask :
                controller.CreateCliAsync(approval, launch.Arguments, launch.WorkingDirectory, terminal.GridSize, preferredDomain),
            controller.SetMessage);
        if (!closing && !alcPanel.IsVisible) terminal.Focus();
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
        WorkspaceButtonStyle.SetIcon(browse, WorkspaceIcon.FolderOpen);
        browse.Name = "BrowseCliExecutable";
        var review = ActionButton("Review launch");
        WorkspaceButtonStyle.SetIcon(review, WorkspaceIcon.Details);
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
        var entries = new List<(CliCandidate Entry, CliCandidate? Launchable)>();

        void Add(CliCandidate entry, CliCandidate? launchable)
        {
            entries.Add((entry, launchable));
            var source = entry.Source == CliSource.Manual
                ? "Manually selected"
                : $"PATH {(entry.PathIndex ?? 0) + 1} · PATHEXT {(entry.ExtensionIndex ?? 0) + 1}";
            var kind = entry.FileKind switch
            {
                CliFileKind.Wrapper => "Wrapper",
                CliFileKind.ReparseAlias => "Alias or redirected path",
                _ => "Executable"
            };
            var starts = launchable is null || launchable == entry ? "" : $"\nStarts {launchable.FullPath}";
            choices.Items.Add(CliText($"{entry.DisplayName} · {source} · {kind}\n{entry.FullPath}{starts}", Text));
        }

        async Task DiscoverAsync()
        {
            browse.IsEnabled = false;
            try
            {
                var found = await Task.Run(() => CliDiscovery.Scan(PathEntries(), PathExtensions())
                    .Select(entry => (Entry: entry, Launchable: AgentExecutables.Launchable(entry))).ToArray());
                if (!IsAlDialogOpen(dialog)) return;
                foreach (var (entry, launchable) in found) Add(entry, launchable);
                status.Text = found.Length == 0 ? "No supported CLI files found on PATH." : "";
                if (found.Length > 0) choices.SelectedIndex = 0;
                choices.Focus();
            }
            catch
            {
                if (IsAlDialogOpen(dialog)) status.Text = "Could not scan PATH.";
                throw;
            }
            finally
            {
                if (IsAlDialogOpen(dialog)) browse.IsEnabled = StorageProvider.CanOpen;
            }
        }
        choices.SelectionChanged += (_, _) =>
        {
            if (choices.SelectedIndex < 0)
            {
                review.IsEnabled = false;
                return;
            }
            var launchable = entries[choices.SelectedIndex].Launchable;
            review.IsEnabled = launchable is not null;
            status.Text = launchable is not null ? "" : "Wrappers and redirected paths are listed for inspection.";
        };
        async Task BrowseAsync()
        {
            IReadOnlyList<IStorageFile> files;
            try
            {
                files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose a command-line executable",
                    AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("Command-line files") { Patterns = ["*.exe", "*.com", "*.cmd", "*.bat", "*.ps1"] }]
                });
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or NotSupportedException or COMException)
            {
                if (IsAlDialogOpen(dialog)) status.Text = "The executable picker could not open.";
                return;
            }
            if (files.Count == 0) return;
            using var file = files[0];
            if (!IsAlDialogOpen(dialog)) return;
            var path = file.TryGetLocalPath();
            var manual = path is null ? null : await Task.Run(() => AgentExecutables.Chosen(path));
            var launchable = manual is null ? null : await Task.Run(() => AgentExecutables.Launchable(manual));
            if (!IsAlDialogOpen(dialog)) return;
            if (manual is null)
            {
                status.Text = "Choose a supported local executable or wrapper.";
                return;
            }
            var index = entries.FindIndex(item => item.Entry == manual);
            if (index < 0)
            {
                index = entries.Count;
                Add(manual, launchable);
            }
            choices.SelectedIndex = index;
        }
        browse.Click += (_, _) => _ = UiCommand.RunAsync(BrowseAsync, "Browse for command-line tool");
        cancel.Click += (_, _) => CloseAlDialog(dialog);
        review.Click += (_, _) =>
        {
            if (choices.SelectedIndex >= 0 && entries[choices.SelectedIndex].Launchable is { } selected)
                CloseAlDialog(dialog, selected);
        };
        return await ShowAlDialogAsync<CliCandidate?>(dialog, () =>
            _ = UiCommand.RunAsync(DiscoverAsync, "Discover command-line tools"));
    }

    internal Task<CliLaunchInput?> ReviewCliAsync(CliApprovalSnapshot snapshot, SessionRecoveryProfile? recovery = null) =>
        RememberedApprovals.Open().ReviewAsync(snapshot,
            comparison => ShowCliReviewAsync(snapshot, comparison, recovery), controller.SetMessage);

    // The host chooses the arguments of an agent, so the review shows none to edit.
    private Task<CliLaunchInput?> ReviewAgentAsync(CliApprovalSnapshot snapshot, string folder) =>
        RememberedApprovals.Open().ReviewAsync(snapshot,
            comparison => ShowCliReviewAsync(snapshot, comparison, null, folder), SayAgent);

    private async Task<CliLaunchInput?> ShowCliReviewAsync(CliApprovalSnapshot snapshot,
        CliApprovalComparison comparison, SessionRecoveryProfile? recovery, string? agentFolder = null)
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
        var notice = ApprovalNotice.Describe(comparison, snapshot.Identity);
        var approval = CliText(notice, comparison.Change == CliApprovalChange.Unchanged ? Muted : Accent);
        approval.Name = "CliApprovalNotice";
        approval.IsVisible = notice.Length > 0;
        var content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 6,
            Children =
            {
                CliText("Executable", Text), executable,
                CliText("SHA-256 fingerprint", Text), digest,
                CliText($"{snapshot.Identity.Size:N0} bytes · Last modified {snapshot.Identity.LastWriteUtc:yyyy-MM-dd HH:mm:ss} UTC", Muted),
                approval,
                CliText("Working directory", Text), directory,
                CliText("Arguments as a JSON array", Text), arguments,
                status, CliActions(cancel, approve)
            }
        };
        if (agentFolder is not null)
        {
            directory.Text = agentFolder;
            var fixedArguments = CliText("AL sets the arguments for this agent.", Muted);
            fixedArguments.Name = "AgentArgumentsNotice";
            var index = content.Children.IndexOf(arguments);
            content.Children.RemoveRange(index - 1, 2);
            content.Children.Insert(index - 1, fixedArguments);
        }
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
        cancel.Click += (_, _) => CloseAlDialog(dialog);
        approve.Click += (_, _) =>
        {
            var path = directory.Text;
            if (path is not { Length: >= 3 } || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
                path[2] is not ('\\' or '/') || path.Any(char.IsControl))
            {
                status.Text = "Enter an absolute local working directory.";
                return;
            }
            if (DiscoveryController.ReadArguments(arguments.Text) is not { } parsed)
            {
                status.Text = "Enter arguments as a JSON array of strings without control characters.";
                return;
            }
            if (recovery is not null && (verifiedContext.IsChecked != true || path != recovery.Folder || !parsed.SequenceEqual(recovery.Arguments())))
            {
                status.Text = "The recovery request changed. Cancel and review it again.";
                return;
            }
            CloseAlDialog(dialog, new CliLaunchInput(path, parsed));
        };
        return await ShowAlDialogAsync<CliLaunchInput?>(dialog, () => directory.Focus());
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

    private static string[] PathEntries() => DiscoveryController.PathEntries();
    private static string[] PathExtensions() => DiscoveryController.PathExtensions();
}
