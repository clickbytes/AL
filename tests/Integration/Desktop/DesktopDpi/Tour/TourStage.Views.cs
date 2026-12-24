using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

// The steps that open a tool, a panel or a width. Each one fails when the view did not open, so that no wrong picture is saved.
internal sealed partial class TourStage
{
    private const RawInputModifiers Chord = RawInputModifiers.Control | RawInputModifiers.Shift;

    internal void Tool(string page)
    {
        var tools = Field<WorkspaceToolHost>("tools");
        var opening = tools.OpenAsync(page);
        TourCapture.Until(Window, () => opening.IsCompleted, $"{page} is still loading.");
        opening.GetAwaiter().GetResult();
        Expect(tools.IsVisible && tools.Current == page, $"{page} did not open.");
    }

    internal void Settings(string page)
    {
        Tool("Settings");
        var settings = Find<SettingsView>(_ => true);
        settings.NavigateTo(new(page));
        TourCapture.Pump(Window);
    }

    internal void Palette(string query = "")
    {
        Press(Key.P, PhysicalKey.P, Chord);
        var palette = Find<CommandPalette>(view => view.IsVisible);
        if (query.Length > 0) Window.KeyTextInput(query);
        TourCapture.Pump(Window);
        Expect(palette.IsVisible, "The palette closed.");
    }

    internal void PaletteEnd()
    {
        Palette();
        // Up from the first entry selects the last one and scrolls to it.
        Press(Key.Up, PhysicalKey.ArrowUp);
    }

    internal void Console()
    {
        Press(Key.Space, PhysicalKey.Space, Chord);
        Expect(Field<Control>("alcPanel").IsVisible, "The AL command console did not open.");
    }

    internal void Explorer()
    {
        Press(Key.O, PhysicalKey.O, Chord);
        Expect(Field<Control>("sidebar").IsVisible, "The Explorer did not open.");
    }

    internal void AllTerminals()
    {
        Explorer();
        Click("OverviewHostToggle");
    }

    internal void Details()
    {
        Press(Key.I, PhysicalKey.I, Chord);
        Expect(Field<Control>("inspectorDock").IsVisible, "The details panel did not open.");
    }

    internal void Find()
    {
        Press(Key.F, PhysicalKey.F, Chord);
        Expect(Field<Control>("search").IsVisible, "Find did not open.");
    }

    internal void Width(int width)
    {
        Window.MinWidth = Math.Min(Window.MinWidth, width);
        Window.Width = width;
        TourCapture.Pump(Window);
        Expect(Math.Abs(Window.ClientSize.Width - width) < 1, $"The window is {Window.ClientSize.Width} wide.");
    }

    private void Click(string name)
    {
        TourCapture.Pump(Window);
        Activate(Find<Button>(button => button.Name == name && button.IsEffectivelyVisible));
    }

    private void Activate(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TourCapture.Pump(Window);
    }

    private void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPress(key, modifiers, physical, "");
        Window.KeyRelease(key, modifiers, physical, "");
        TourCapture.Pump(Window);
    }

    private static void Expect(bool shown, string message)
    {
        if (!shown) throw new InvalidOperationException(message);
    }
}
