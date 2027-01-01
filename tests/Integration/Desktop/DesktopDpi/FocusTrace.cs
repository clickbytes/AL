using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

/// <summary>
/// The last changes of the keyboard focus, for the message of a check that lost it. All windows of the process share one
/// focus, so that code of another window can take it.
/// </summary>
internal sealed class FocusTrace : IDisposable
{
    private const int Kept = 12;
    private readonly Queue<string> changes = new();
    private readonly IDisposable[] handlers;

    internal FocusTrace() => handlers =
    [
        InputElement.GotFocusEvent.AddClassHandler<TopLevel>((top, e) => Add("got", top, e), handledEventsToo: true),
        InputElement.LostFocusEvent.AddClassHandler<TopLevel>((top, e) => Add("lost", top, e), handledEventsToo: true)
    ];

    internal string Describe(TopLevel window) =>
        $" Focus is on {Name(window.FocusManager?.GetFocusedElement())}, checked window #{window.GetHashCode()}, " +
        $"now {Environment.TickCount64}. Last changes:\n  {string.Join("\n  ", changes)}";

    public void Dispose()
    {
        foreach (var handler in handlers) handler.Dispose();
    }

    private void Add(string change, TopLevel window, RoutedEventArgs e)
    {
        var callers = new StackTrace().GetFrames().Select(frame => frame.GetMethod())
            .Where(method => method?.DeclaringType is { } type && type != typeof(FocusTrace) &&
                type.Assembly.GetName().Name is "AL.Desktop" or "AL.Desktop.Kit" or "AL.Desktop.Resources" or
                    "AL.Desktop.Terminal" or "AL.Desktop.Tools" or "DesktopDpi")
            .Select(method => $"{method!.DeclaringType!.Name}.{method.Name}").Take(5);
        if (changes.Count == Kept) changes.Dequeue();
        changes.Enqueue($"{Environment.TickCount64} {change} {Name(e.Source)} in #{window.GetHashCode()} by {string.Join(" < ", callers)}");
    }

    private static string Name(object? element) => element is Control control
        ? $"{control.GetType().Name} {control.Name}" : element?.GetType().Name ?? "nothing";
}
