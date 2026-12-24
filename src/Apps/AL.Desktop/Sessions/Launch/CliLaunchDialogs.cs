using System.Runtime.InteropServices;
using AL.Discovery;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

internal sealed record CliDialogBrushes(IBrush Surface, IBrush Text, IBrush Muted, IBrush Accent);

/// <summary>The dialogs that find and review an executable, for any window with an AlDialogHost.</summary>
internal sealed class CliLaunchDialogs(Window owner, Func<TerminalTheme> theme, Func<CliDialogBrushes> colors,
    Func<string, WorkspaceButtonVariant, Button> button)
{
    private CliDialogBrushes Brushes => colors();
    internal Window Owner => owner;
    internal TerminalTheme Theme => theme();

    internal const string ReviewLaunch = "Review launch";

    /// <param name="action">What the button that takes the chosen program says.</param>
    internal async Task<CliCandidate?> PickAsync(string action = ReviewLaunch)
    {
        var choices = new ListBox { Name = "CliCandidates" };
        AutomationProperties.SetName(choices, "Discovered command-line tools");
        var status = Line("Scanning PATH…", Brushes.Muted);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var cancel = button("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.IsCancel = true;
        var browse = button("Browse…", WorkspaceButtonVariant.Secondary);
        WorkspaceButtonStyle.SetIcon(browse, WorkspaceIcon.FolderOpen);
        browse.Name = "BrowseCliExecutable";
        var review = button(action, WorkspaceButtonVariant.Primary);
        WorkspaceButtonStyle.SetIcon(review, WorkspaceIcon.Details);
        review.Name = "ReviewCliLaunch";
        review.IsDefault = true;
        review.IsEnabled = false;
        var actions = Actions(browse, cancel, review);
        var content = new Grid
        {
            Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto,Auto"), RowSpacing = 10,
            Children = { choices, status, actions }
        };
        Grid.SetRow(status, 1);
        Grid.SetRow(actions, 2);
        var dialog = Dialog("Discover command-line tools", 650, content);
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
            choices.Items.Add(Line($"{entry.DisplayName} · {source} · {kind}\n{entry.FullPath}{starts}", Brushes.Text));
        }

        async Task DiscoverAsync()
        {
            browse.IsEnabled = false;
            try
            {
                var found = await Task.Run(() => CliDiscovery.Scan(DiscoveryController.PathEntries(), DiscoveryController.PathExtensions())
                    .Select(entry => (Entry: entry, Launchable: AgentExecutables.Launchable(entry))).ToArray());
                if (!IsOpen(dialog)) return;
                foreach (var (entry, launchable) in found) Add(entry, launchable);
                status.Text = found.Length == 0 ? "No supported CLI files found on PATH." : "";
                if (found.Length > 0) choices.SelectedIndex = 0;
                choices.Focus();
            }
            catch
            {
                if (IsOpen(dialog)) status.Text = "Could not scan PATH.";
                throw;
            }
            finally
            {
                if (IsOpen(dialog)) browse.IsEnabled = owner.StorageProvider.CanOpen;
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
                files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose a command-line executable",
                    AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("Command-line files") { Patterns = ["*.exe", "*.com", "*.cmd", "*.bat", "*.ps1"] }]
                });
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or NotSupportedException or COMException)
            {
                if (IsOpen(dialog)) status.Text = "The executable picker could not open.";
                return;
            }
            if (files.Count == 0) return;
            using var file = files[0];
            if (!IsOpen(dialog)) return;
            var path = file.TryGetLocalPath();
            var manual = path is null ? null : await Task.Run(() => AgentExecutables.Chosen(path));
            var launchable = manual is null ? null : await Task.Run(() => AgentExecutables.Launchable(manual));
            if (!IsOpen(dialog)) return;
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
        cancel.Click += (_, _) => Close(dialog);
        review.Click += (_, _) =>
        {
            if (choices.SelectedIndex >= 0 && entries[choices.SelectedIndex].Launchable is { } selected)
                Close(dialog, selected);
        };
        return await ShowAsync<CliCandidate?>(dialog, () =>
            _ = UiCommand.RunAsync(DiscoverAsync, "Discover command-line tools"));
    }

    internal async Task<CliLaunchInput?> ShowReviewAsync(CliApprovalSnapshot snapshot,
        CliApprovalComparison comparison, SessionRecoveryProfile? recovery, string? fixedFolder = null,
        string argumentsNotice = "AL sets the arguments for this agent.")
    {
        var directory = new TextBox
        {
            Name = "CliWorkingDirectory", Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        AutomationProperties.SetName(directory, "Working directory");
        var arguments = new TextBox { Name = "CliArguments", Text = "[]", AcceptsReturn = true, MinHeight = 48, MaxHeight = 120 };
        AutomationProperties.SetName(arguments, "Arguments as a JSON array");
        var cancel = button("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.IsCancel = true;
        var approve = button("Approve and launch", WorkspaceButtonVariant.Primary);
        approve.Name = "ApproveAndLaunchCli";
        var status = Line("", Brushes.Muted);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 6,
            Children =
            {
                Line("Working directory", Brushes.Text), directory,
                Line("Arguments as a JSON array", Brushes.Text), arguments,
                status, Actions(cancel, approve)
            }
        };
        content.Children.InsertRange(0, FileFacts(snapshot, comparison));
        // The caller sets the arguments; only the folder can change here.
        if (fixedFolder is not null)
        {
            directory.Text = fixedFolder;
            var fixedArguments = Line(argumentsNotice, Brushes.Muted);
            fixedArguments.Name = "FixedArgumentsNotice";
            var index = content.Children.IndexOf(arguments);
            content.Children.RemoveRange(index - 1, 2);
            content.Children.Insert(index - 1, fixedArguments);
        }
        var verifiedContext = new CheckBox { Name = "ConfirmRecoveryContext", Foreground = Brushes.Text };
        if (recovery is not null)
        {
            verifiedContext.Content = "I checked this SSH destination and configuration.";
            approve.IsEnabled = false;
            verifiedContext.IsCheckedChanged += (_, _) => approve.IsEnabled = verifiedContext.IsChecked == true;
            content.Children.Insert(content.Children.Count - 1, verifiedContext);
            directory.Text = recovery.Folder;
            directory.IsReadOnly = arguments.IsReadOnly = true;
            arguments.Text = "[" + string.Join(", ", recovery.Arguments().Select(value => "\"" + value + "\"")) + "]";
            content.Children.Insert(0,
                Line("Open a new SSH connection. Check the alias and your local SSH configuration.", Brushes.Accent));
        }
        var dialog = Dialog("Approve CLI launch", 590, content);
        dialog.SizeToContent = SizeToContent.Height;
        cancel.Click += (_, _) => Close(dialog);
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
            Close(dialog, new CliLaunchInput(path, parsed));
        };
        return await ShowAsync<CliLaunchInput?>(dialog, () => directory.Focus());
    }

    /// <summary>The review of an approval alone: the file, with no folder and no arguments.</summary>
    internal Task<bool> ShowApprovalAsync(string title, CliApprovalSnapshot snapshot, CliApprovalComparison comparison)
    {
        var cancel = button("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.IsCancel = true;
        var approve = button("Approve", WorkspaceButtonVariant.Primary);
        approve.Name = "ApproveCli";
        var content = new StackPanel { Margin = new Thickness(16), Spacing = 6 };
        content.Children.AddRange(FileFacts(snapshot, comparison));
        content.Children.Add(Actions(cancel, approve));
        var dialog = Dialog(title, 590, content);
        dialog.SizeToContent = SizeToContent.Height;
        cancel.Click += (_, _) => Close(dialog);
        approve.Click += (_, _) => Close(dialog, true);
        return ShowAsync<bool>(dialog, () => cancel.Focus());
    }

    // What the user approves: this file, with this fingerprint, and whether it changed since the last time.
    private Control[] FileFacts(CliApprovalSnapshot snapshot, CliApprovalComparison comparison)
    {
        var executable = new TextBox { Text = snapshot.Candidate.FullPath, IsReadOnly = true };
        AutomationProperties.SetName(executable, "Executable path");
        var digest = new TextBox { Text = snapshot.Identity.Sha256, IsReadOnly = true };
        AutomationProperties.SetName(digest, "SHA-256 fingerprint");
        var notice = ApprovalNotice.Describe(comparison, snapshot.Identity);
        var approval = Line(notice, comparison.Change == CliApprovalChange.Unchanged ? Brushes.Muted : Brushes.Accent);
        approval.Name = "CliApprovalNotice";
        approval.IsVisible = notice.Length > 0;
        return
        [
            Line("Executable", Brushes.Text), executable,
            Line("SHA-256 fingerprint", Brushes.Text), digest,
            Line($"{snapshot.Identity.Size:N0} bytes · Last modified {snapshot.Identity.LastWriteUtc:yyyy-MM-dd HH:mm:ss} UTC", Brushes.Muted),
            approval
        ];
    }

    internal Window Dialog(string title, double width, Control content) => new()
    {
        Title = title, Width = width, CanResize = false, ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        RequestedThemeVariant = owner.RequestedThemeVariant, Background = Brushes.Surface, Content = content
    };

    internal static TextBlock Line(string text, IBrush brush) => new()
    {
        Text = text, Foreground = brush, TextWrapping = TextWrapping.Wrap
    };

    internal static StackPanel Actions(params Button[] buttons)
    {
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8
        };
        actions.Children.AddRange(buttons);
        return actions;
    }

    internal async Task<string?> PickFolderAsync(string title)
    {
        if (!owner.StorageProvider.CanPickFolder) return null;
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title, AllowMultiple = false
        });
        if (folders.Count == 0) return null;
        using var folder = folders[0];
        return folder.TryGetLocalPath();
    }

    private Task<T> ShowAsync<T>(Window dialog, Action opened) =>
        AlDialogHost.For(owner).ShowAsync<T>(dialog, theme(), opened);

    private bool IsOpen(Window dialog) => AlDialogHost.For(owner).Contains(dialog);

    private void Close(Window dialog, object? result = null) => AlDialogHost.For(owner).Close(dialog, result);
}
