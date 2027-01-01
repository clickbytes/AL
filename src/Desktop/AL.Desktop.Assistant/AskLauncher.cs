using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

internal static class AskLauncher
{
    internal static void Update(ContentControl launcher, string? mark)
    {
        var caption = mark switch
        {
            "…" => "Ask AL …",
            "✓" => "Ask AL ✓",
            "!" => "Ask AL !",
            _ => "Ask AL"
        };
        if (launcher.Content as string == caption) return;
        launcher.Content = caption;
        AutomationProperties.SetName(launcher, mark switch
        {
            "…" => "Ask AL · Question in progress",
            "✓" => "Ask AL · Answer ready",
            "!" => "Ask AL · Review result",
            _ => "Ask AL"
        });
    }
}
