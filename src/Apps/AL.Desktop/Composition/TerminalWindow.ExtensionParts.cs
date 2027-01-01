using AL.Extensions;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ExtensionPresenter Extensions => field ??= new(extensionHost);
    private IReadOnlyList<ExtensionPackage> registeredExtensions => Extensions.Packages;

    private Task ChooseExtensionsAsync()
    {
        var screen = Screens.ScreenFromWindow(this);
        var height = screen is null ? 470 : Math.Clamp(screen.WorkingArea.Height / screen.Scaling - 60, 260, 470);
        return new ExtensionDialog(Extensions, Dialogs, Context.Brushes, Seen, Seen, controller, Context.Opener, launchDefaults)
            .ShowAsync(height, RequestedThemeVariant);
    }
}
