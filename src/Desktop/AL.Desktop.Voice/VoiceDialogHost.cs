using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace AL.Desktop;

/// <summary>Events a push-to-talk session needs even when the editor has the keyboard.</summary>
internal interface IVoiceDialogHost
{
    IDialogs Dialogs { get; }
    bool IsActive { get; }
    event EventHandler? Deactivated;
    event EventHandler<KeyEventArgs> KeyReleased;
    void PresentInPlace(Window dialog, Control? surface);
}

internal sealed class VoiceDialogHost(Window window, IDialogs dialogs) : IVoiceDialogHost
{
    public IDialogs Dialogs => dialogs;
    public bool IsActive => window.IsActive;
    public event EventHandler? Deactivated
    {
        add => window.Deactivated += value;
        remove => window.Deactivated -= value;
    }

    public event EventHandler<KeyEventArgs> KeyReleased
    {
        add => window.AddHandler(InputElement.KeyUpEvent, value, RoutingStrategies.Tunnel, handledEventsToo: true);
        remove => window.RemoveHandler(InputElement.KeyUpEvent, value);
    }

    public void PresentInPlace(Window dialog, Control? surface) => AlDialogHost.For(window).PresentInPlace(dialog, surface);
}
