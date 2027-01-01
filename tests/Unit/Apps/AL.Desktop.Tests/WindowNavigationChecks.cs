using AL.Desktop;
using AL.Session.Contracts;

internal static class WindowNavigationChecks
{
    internal static void Run()
    {
        var navigation = new WindowNavigationState();
        var terminal = new SessionInfo(Guid.NewGuid(), "cmd", 11, 0, 1, true, false);
        SessionInfo[] entries = [terminal];
        var screen = Guid.NewGuid();
        navigation.Tabs.Add(screen);
        navigation.SelectedScreen = screen;
        Require(navigation.Update(entries, true));
        Require(!navigation.Update(entries, true));
        Require(navigation.Update(entries, false));
        navigation.Invalidate();
        Require(navigation.Update(entries, false));
        Require(navigation.Update([], true));
        // The host's list neither opens nor closes a screen.
        Require(navigation.Tabs.Views.Single().ViewId == screen && navigation.SelectedScreen == screen);
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("The state of the screens is wrong.");
    }
}
