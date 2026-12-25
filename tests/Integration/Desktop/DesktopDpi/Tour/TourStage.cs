using AL.Desktop;
using Avalonia.Controls;
using Avalonia.VisualTree;

/// <summary>
/// The steps that open a view in the window of a <see cref="TourScene"/>. Each one fails when the view did not open,
/// so that no wrong picture is saved.
/// </summary>
internal sealed partial class TourStage(TourScene scene)
{
    private TerminalWindow Window => scene.Window;

    private T Field<T>(string name) => scene.Field<T>(name);

    private T Find<T>(Func<T, bool> match) where T : Control => Find(Window, match);

    private static T Find<T>(Control root, Func<T, bool> match) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(match)
        ?? throw new InvalidOperationException($"No {typeof(T).Name} for this view.");

    private static void Expect(bool shown, string message)
    {
        if (!shown) throw new InvalidOperationException(message);
    }
}
