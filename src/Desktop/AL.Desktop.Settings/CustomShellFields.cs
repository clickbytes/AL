using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>
/// The executable and the arguments of the custom shell. Both make one setting. Only the kind of file is checked
/// here; approval happens when the shell starts.
/// </summary>
internal sealed class CustomShellFields : StackPanel
{
    private readonly SettingsTextField path;
    private readonly SettingsTextField arguments;
    private readonly Button remove;
    private bool saved;

    /// <summary>A valid shell, or null to remove it.</summary>
    internal event Action<CustomShellSettings?>? Chosen;

    internal CustomShellFields(IBrush text, IBrush muted, IBrush border, IBrush alert)
    {
        Spacing = 6;
        var pathBox = new TextBox { Name = "CustomShellPath", HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(pathBox, "Custom shell executable");
        path = new SettingsTextField(pathBox, alert);
        var argumentBox = new TextBox
        {
            Name = "CustomShellArguments", AcceptsReturn = true, MinHeight = 72, MaxHeight = 140,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(argumentBox, "Arguments, one per line");
        arguments = new SettingsTextField(argumentBox, alert);
        path.Submitted += Submit;
        arguments.Submitted += Submit;

        var browse = WorkspaceButtonStyle.CreateOutline("Browse…", text, border, "BrowseCustomShell");
        browse.Click += (_, _) => _ = UiCommand.RunAsync(BrowseAsync, "Browse for a custom shell");
        AttachedToVisualTree += (_, _) => browse.IsEnabled = TopLevel.GetTopLevel(this)?.StorageProvider.CanOpen == true;
        remove = WorkspaceButtonStyle.CreateOutline("Remove", text, border, "RemoveCustomShell");
        AutomationProperties.SetName(remove, "Remove the custom shell");
        remove.IsEnabled = false;
        remove.Click += (_, _) =>
        {
            Chosen?.Invoke(null);
            Revert();
        };

        Children.Add(Label("Custom shell", text));
        Children.Add(Label("Executable (.exe)", muted));
        Children.Add(path);
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { browse, remove } });
        Children.Add(Label("Arguments, one per line", muted));
        Children.Add(arguments);
        Children.Add(Label("AL asks you to approve the file before it first runs and again when it changes.", muted));
    }

    internal Control FirstField => path.Box;

    internal void Show(string executable, string argumentLines)
    {
        saved = executable.Length > 0;
        remove.IsEnabled = saved;
        path.Show(executable);
        arguments.Show(argumentLines);
    }

    internal void Revert()
    {
        path.Revert();
        arguments.Revert();
    }

    internal bool TryRevert() => path.TryRevert() || arguments.TryRevert();

    /// <summary>Takes a file that the person picked. The saved arguments belong to the saved file.</summary>
    internal void Choose(string file)
    {
        path.Box.Text = file;
        if (!string.Equals(file, path.Stored, StringComparison.OrdinalIgnoreCase)) arguments.Box.Text = "";
        Submit();
    }

    /// <summary>Takes what was typed and not yet left, before the page goes away.</summary>
    internal void SubmitPending()
    {
        path.Submit();
        arguments.Submit();
    }

    private async Task BrowseAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a shell executable",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Executables") { Patterns = ["*.exe"] }]
        });
        if (files.Count == 0) return;
        using var file = files[0];
        if (file.TryGetLocalPath() is { } chosen) Choose(chosen);
    }

    private void Submit()
    {
        var executable = path.Text.Trim();
        if (executable.Length == 0)
        {
            path.Accept();
            arguments.Accept();
            // Without a saved shell there is nothing to remove, and typed arguments wait for their file.
            if (!saved) return;
            Chosen?.Invoke(null);
            Revert();
            return;
        }

        var file = AL.Discovery.CliDiscovery.ManualCandidate("generic", executable);
        if (file is not { CanRequestApproval: true })
        {
            path.Refuse("Choose a local native executable (.exe).");
            return;
        }
        path.Accept();
        var shell = new CustomShellSettings(file.FullPath, CustomShellSettings.ReadArguments(arguments.Text));
        if (!shell.IsValid())
        {
            arguments.Refuse(
                $"Use at most {CustomShellSettings.MaximumArguments} short arguments without control characters.");
            return;
        }
        arguments.Accept();
        Chosen?.Invoke(shell);
        Revert();
    }

    private static TextBlock Label(string value, IBrush color) => new()
    {
        Text = value, Foreground = color, FontSize = WorkspaceStyle.FontSize, TextWrapping = TextWrapping.Wrap
    };
}
