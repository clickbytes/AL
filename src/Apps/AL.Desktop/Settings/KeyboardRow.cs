using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// One action of the keyboard list: its place, its keys as a button and, while that button records, what can be done.
/// </summary>
internal sealed class KeyboardRow : StackPanel
{
    private const string Hint = "Press a shortcut. Enter saves. Esc cancels.";
    private readonly ShortcutAction action;
    private readonly Action<ShortcutEdit> changed;
    private readonly SettingsBrushes brushes;
    private readonly Button? keys;
    private readonly TextBlock fixedKeys;
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, FontSize = WorkspaceStyle.FontSize };
    private readonly WrapPanel choices = new()
    {
        Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 4, IsVisible = false
    };
    private readonly Button remove;
    private readonly Button reset;
    private readonly Button move;
    private readonly Button cancel;
    private ShortcutSelection shown = ShortcutSelection.Default;
    private ShortcutRecorder? recorder;

    internal KeyboardRow(ShortcutAction action, SettingsBrushes brushes, Action<ShortcutEdit> changed)
    {
        this.action = action;
        this.changed = changed;
        this.brushes = brushes;
        Spacing = 3;
        Name = $"ShortcutRow_{action.Key}";
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,110,190"), MinHeight = 28 };
        var title = Text(action.Title, brushes.Text);
        var place = Text(action.Place, brushes.Muted);
        Grid.SetColumn(place, 1);
        line.Children.Add(title);
        line.Children.Add(place);
        fixedKeys = Text("", brushes.Muted);
        Control last = fixedKeys;
        if (action.Editable)
        {
            keys = WorkspaceButtonStyle.CreateOutline("", brushes.Text, brushes.Border, $"ShortcutKeys_{action.Key}");
            keys.HorizontalAlignment = HorizontalAlignment.Stretch;
            keys.Click += (_, _) => Start();
            keys.AddHandler(KeyDownEvent, Record, RoutingStrategies.Tunnel);
            last = keys;
        }
        Grid.SetColumn(last, 2);
        line.Children.Add(last);
        Children.Add(line);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        message.IsVisible = false;
        Children.Add(message);

        remove = Choice("Remove", "ShortcutRemove_", () => Save(new(action.Key, null)));
        reset = Choice("Reset", "ShortcutReset_", RestoreDefault);
        move = Choice("Move to this action", "ShortcutMove_", () =>
        {
            if (recorder?.Move() is { } edit) Save(edit);
        });
        cancel = Choice("Cancel", "ShortcutCancel_", Stop);
        Children.Add(choices);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (recorder is null || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            Stop();
        });

        Button Choice(string content, string prefix, Action run)
        {
            var button = WorkspaceButtonStyle.CreateOutline(content, brushes.Text, brushes.Border, prefix + action.Key);
            button.Click += (_, _) => run();
            choices.Children.Add(button);
            return button;
        }

        TextBlock Text(string value, IBrush color) => new()
        {
            Text = value, Foreground = color, FontSize = WorkspaceStyle.FontSize,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
        };
    }

    internal ShortcutAction Listed => action;
    internal bool IsRecording => recorder is not null;

    internal void Show(ShortcutSelection selection)
    {
        shown = selection;
        Refresh();
    }

    // Another window can turn this tool off while a shortcut is being recorded.
    internal void SetListed(bool visible)
    {
        if (!visible && recorder is not null)
        {
            recorder = null;
            Refresh();
        }
        IsVisible = visible;
    }

    // Focus that leaves the row cancels.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsKeyboardFocusWithinProperty || IsKeyboardFocusWithin || recorder is null) return;
        recorder = null;
        Refresh();
    }

    private void Start()
    {
        if (recorder is not null) return;
        recorder = new ShortcutRecorder(action, shown);
        keys!.Focus();
        Refresh();
    }

    private void Record(object? sender, KeyEventArgs e)
    {
        // Without a recording, Enter and Space press the button.
        if (recorder is null || e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or
                Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        // Tab reaches the choices beside the row, and leaves it.
        if (e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift) return;
        e.Handled = true;
        if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.Escape) Stop();
        else if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.Enter)
        {
            if (recorder.Confirm() is { } edit) Save(edit);
            else if (recorder.Pressed is null) Stop();
        }
        else
        {
            recorder.Press(new KeyChord(e.Key, e.KeyModifiers));
            Refresh();
        }
    }

    private void RestoreDefault()
    {
        if (recorder is null) return;
        if (action.Default is not { } chord)
        {
            Save(new(action.Key, null));
            return;
        }
        recorder.Restore(chord);
        if (recorder.Confirm() is { } edit) Save(edit);
        else
        {
            keys!.Focus();
            Refresh();
        }
    }

    private void Save(ShortcutEdit edit)
    {
        Stop();
        changed(edit);
    }

    private void Stop()
    {
        // The choices are about to hide: focus stays on the row.
        if (IsKeyboardFocusWithin) keys!.Focus();
        recorder = null;
        Refresh();
    }

    private void Refresh()
    {
        var text = shown.Describe(action.Key);
        if (keys is null)
        {
            fixedKeys.Text = $"{text} · Fixed";
            AutomationProperties.SetName(this, $"{action.Title}, {text}, fixed");
            return;
        }
        keys.Content = recorder is null ? text : recorder.Pressed?.ToString() ?? "Press keys…";
        keys.BorderBrush = recorder is null ? brushes.Border : brushes.Accent;
        keys.Foreground = recorder is null ? brushes.Text : brushes.Accent;
        AutomationProperties.SetName(keys, $"{action.Title}, {keys.Content}. " + (recorder is null ? "Change shortcut" : Hint));
        message.Text = recorder is null ? "" : recorder.Refusal ?? Hint;
        // Only a refused chord is a warning.
        message.Foreground = recorder?.Refusal is null ? brushes.Muted : brushes.Alert;
        message.IsVisible = choices.IsVisible = recorder is not null;
        remove.IsVisible = reset.IsVisible = recorder is { Conflicts: false };
        move.IsVisible = recorder is { CanMove: true };
        cancel.IsVisible = recorder is { Conflicts: true };
    }
}
