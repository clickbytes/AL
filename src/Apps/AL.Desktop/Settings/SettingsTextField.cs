using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// A text of one setting. It is submitted on Enter or lost focus, restored on Escape, and shows under itself why a
/// typed value was not taken. Its owner validates and saves.
/// </summary>
internal sealed class SettingsTextField : StackPanel
{
    private readonly TextBlock reason;
    private string stored = "";

    internal TextBox Box { get; }

    /// <summary>The person is done with a text that differs from the stored one.</summary>
    internal event Action? Submitted;

    internal SettingsTextField(TextBox box, IBrush alert)
    {
        Box = box;
        Spacing = 3;
        reason = new TextBlock
        {
            Name = box.Name + "Reason", Foreground = alert, FontSize = WorkspaceStyle.FontSize,
            TextWrapping = TextWrapping.Wrap, IsVisible = false
        };
        AutomationProperties.SetLiveSetting(reason, AutomationLiveSetting.Polite);
        Children.Add(box);
        Children.Add(reason);
        box.LostFocus += (_, _) => Submit();
        box.KeyDown += (_, e) =>
        {
            // Enter starts a new line in a field of several lines.
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || box.AcceptsReturn) return;
            e.Handled = true;
            Submit();
        };
    }

    internal string Text => Box.Text ?? "";

    /// <summary>The saved value that was shown last.</summary>
    internal string Stored => stored;

    private bool Changed => Text.ReplaceLineEndings("\n") != stored;

    /// <summary>A stored value that changed replaces the text. Otherwise what the person typed stays.</summary>
    internal void Show(string value)
    {
        if (value == stored) return;
        stored = value;
        Revert();
    }

    internal void Revert()
    {
        Box.Text = stored;
        Accept();
    }

    internal void Refuse(string why)
    {
        reason.Text = why;
        reason.IsVisible = true;
        AutomationProperties.SetHelpText(Box, why);
    }

    internal void Accept()
    {
        reason.IsVisible = false;
        AutomationProperties.SetHelpText(Box, "");
    }

    /// <summary>Escape in this field. False when there is nothing to restore, so that the key can leave the page.</summary>
    internal bool TryRevert()
    {
        if (!Box.IsFocused || !Changed && !reason.IsVisible) return false;
        Revert();
        return true;
    }

    /// <summary>Submits a typed text that differs from the stored one.</summary>
    internal void Submit()
    {
        if (Changed) Submitted?.Invoke();
        else Accept();
    }
}
