using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>Enters and leaves the scopes of one window's surfaces as they show, hide and take the focus.</summary>
internal sealed class InputSurfaces
{
    private readonly InputScopes scopes;
    private readonly Action quickAsk;
    private readonly Action rightDock;

    internal InputSurfaces(InputScopes scopes, AlDialogHost dialogs, WorkspaceToolHost tools, Control find,
        Control palette, Control console, Control explorer, Control dockHost, WorkspaceToolDock dock,
        Control askCard, Func<string> askTarget)
    {
        this.scopes = scopes;
        Follow(find, Visual.IsVisibleProperty, () => InputScope.Find);
        Follow(palette, Visual.IsVisibleProperty, () => InputScope.Palette);
        Follow(console, Visual.IsVisibleProperty, () => InputScope.CommandConsole);
        Follow(explorer, InputElement.IsKeyboardFocusWithinProperty, () => InputScope.Explorer);
        rightDock = Follow(dockHost, InputElement.IsKeyboardFocusWithinProperty,
            () => InputScope.RightDock(WorkspaceToolDock.Label(dock.Current)));
        dock.Changed += _ => rightDock();
        quickAsk = Follow(askCard, Visual.IsVisibleProperty, () => InputScope.QuickAsk(askTarget()));
        var page = Follow(tools, Visual.IsVisibleProperty, () => InputScope.ToolPage(tools.Current));
        tools.Changed += page;
        var dialog = scopes.Follow(() => dialogs.IsOpen ? InputScope.Dialog : null);
        dialogs.Changed += dialog;
    }

    /// <summary>Quick Ask AL may say something else about its keys now.</summary>
    internal void AskTargetChanged() => quickAsk();

    /// <summary>A restored layout can show another page of the right dock without saying so.</summary>
    internal void DockPageChanged() => rightDock();

    // The scope is entered while the property says that the surface holds the keys.
    private Action Follow(Control surface, AvaloniaProperty holds, Func<InputScope> scope)
    {
        var follow = scopes.Follow(() => surface.GetValue(holds) is true ? scope() : null);
        surface.PropertyChanged += (_, change) =>
        {
            if (change.Property == holds) follow();
        };
        follow();
        return follow;
    }
}
