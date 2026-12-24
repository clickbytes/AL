using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private sealed record CustomShellChoice(CustomShellSettings? Shell);

    internal PerUserGitBash PerUserShell { get; set; } = PerUserGitBash.OfThisUser;

    private async Task ChooseCustomShellAsync(string? suggested)
    {
        if (closing) return;
        var current = settings.Current.CustomShell;
        var path = new TextBox { Name = "CustomShellPath", Text = suggested ?? current?.ExecutablePath ?? "" };
        AutomationProperties.SetName(path, "Custom shell executable");
        var arguments = new TextBox
        {
            Name = "CustomShellArguments", // The saved arguments belong to the saved file.
            Text = string.Join('\n', suggested is null ? current?.Arguments ?? [] : []),
            AcceptsReturn = true, MinHeight = 72, MaxHeight = 140
        };
        AutomationProperties.SetName(arguments, "Arguments, one per line");
        var browse = ActionButton("Browse…");
        browse.Name = "BrowseCustomShell";
        browse.IsEnabled = StorageProvider.CanOpen;
        var remove = ActionButton("Remove");
        remove.Name = "RemoveCustomShell";
        remove.IsEnabled = current is not null;
        var cancel = ActionButton("Cancel");
        cancel.Name = "CancelCustomShell";
        cancel.IsCancel = true;
        var save = ActionButton("Save", WorkspaceButtonVariant.Primary);
        save.Name = "SaveCustomShell";
        save.IsDefault = true;
        var status = CliText("", Muted);
        status.Name = "CustomShellStatus";
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var dialog = CliDialog("Custom shell", 520, new StackPanel
        {
            Margin = new Thickness(16), Spacing = 8,
            Children =
            {
                CliText("Executable (.exe)", Text), path,
                new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { browse } },
                CliText("Arguments, one per line", Text), arguments,
                CliText("AL asks you to approve the file before it first runs and again when it changes.", Muted),
                status, CliActions(remove, cancel, save)
            }
        });
        dialog.SizeToContent = SizeToContent.Height;

        async Task BrowseAsync()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a shell executable",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Executables") { Patterns = ["*.exe"] }]
            });
            if (files.Count == 0) return;
            using var file = files[0];
            if (file.TryGetLocalPath() is { } chosen) path.Text = chosen;
        }
        browse.Click += (_, _) => _ = UiCommand.RunAsync(BrowseAsync, "Browse for a custom shell");
        remove.Click += (_, _) => CloseAlDialog(dialog, new CustomShellChoice(null));
        cancel.Click += (_, _) => CloseAlDialog(dialog, null);
        save.Click += (_, _) =>
        {
            // Only the kind of file is checked here. Approval happens when the shell starts.
            var file = AL.Discovery.CliDiscovery.ManualCandidate("generic", (path.Text ?? "").Trim());
            if (file is not { CanRequestApproval: true })
            {
                status.Text = "Choose a local native executable (.exe).";
                return;
            }
            var shell = new CustomShellSettings(file.FullPath, CustomShellSettings.ReadArguments(arguments.Text ?? ""));
            if (!shell.IsValid())
            {
                status.Text = $"Use at most {CustomShellSettings.MaximumArguments} short arguments without control characters.";
                return;
            }
            CloseAlDialog(dialog, new CustomShellChoice(shell));
        };
        if (await ShowAlDialogAsync<CustomShellChoice?>(dialog, () => path.Focus()) is not { } choice || closing) return;
        if (CommitDesktopPreferences(saved => saved with { CustomShell = choice.Shell }) is not { } committed) return;
        foreach (var window in PreferenceWindows())
        {
            if (window.closing) continue;
            window.settings.AcceptAppearance(committed);
            window.RefreshSettingsView();
        }
        Notify(choice.Shell is null ? "Custom shell removed." : $"Custom shell set to {choice.Shell.FileName}.", NoticeSeverity.Success);
    }
}
