using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

// The steps that open a tool, a panel or a width.
internal sealed partial class TourStage
{
    private const RawInputModifiers Chord = RawInputModifiers.Control | RawInputModifiers.Shift;

    internal void Tool(string page)
    {
        var tools = Field<WorkspaceToolHost>("tools");
        var opening = tools.OpenAsync(page);
        TourCapture.Until(Window, () => opening.IsCompleted, $"{page} is still loading.");
        Expect(opening.GetAwaiter().GetResult() && tools.IsVisible && tools.Current == page, $"{page} did not open.");
    }

    internal void Settings(string page)
    {
        Tool("Settings");
        var settings = Find<SettingsView>(_ => true);
        settings.NavigateTo(new(page));
        TourCapture.Pump(Window);
        // An unknown page leaves the page that was there, without a word.
        Expect(TourScene.Member(settings, "selectedTarget") is SettingsTarget selected && selected.PageId == page,
            $"Settings has no page “{page}”.");
    }

    internal void Palette(string query = "")
    {
        Press(Key.P, PhysicalKey.P, Chord);
        var palette = Find<CommandPalette>(view => view.IsVisible);
        if (query.Length > 0) Window.KeyTextInput(query);
        TourCapture.Pump(Window);
        var typed = Find<TextBox>(palette, box => box.Name == "PaletteInput").Text ?? "";
        Expect(palette.IsVisible && typed == query, $"The palette shows the query “{typed}”.");
    }

    internal void PaletteEnd()
    {
        Palette();
        // Up from the first entry selects the last one and scrolls to it.
        Press(Key.Up, PhysicalKey.ArrowUp);
        var results = Find<ListBox>(list => list.Name == "PaletteResults");
        Expect(results.ItemCount > 1 && results.SelectedIndex == results.ItemCount - 1,
            "The last entry of the palette is not selected.");
    }

    internal void Console()
    {
        Press(Key.Space, PhysicalKey.Space, Chord);
        Expect(Field<Control>("alcPanel").IsVisible, "The AL command console did not open.");
    }

    internal void Explorer()
    {
        Press(Key.O, PhysicalKey.O, Chord);
        Expect(Window.Context.Sides.Explorer.IsVisible, "The Explorer did not open.");
    }

    internal void AllTerminals()
    {
        Explorer();
        Click("OverviewHostToggle");
        Find<TextBlock>(Window.Context.Sides.Explorer, text => text.Text == "ALL TERMINALS" && text.IsEffectivelyVisible);
    }

    internal void Details()
    {
        Press(Key.I, PhysicalKey.I, Chord);
        Expect(Window.Context.Sides.Dock.IsVisible, "The details panel did not open.");
        // The saved CPU policy arrives after the resource sample has stopped reporting Busy.
        if (scene.Connected)
            TourCapture.Until(Window, () => Window.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                label.IsEffectivelyVisible && label.Text?.StartsWith("Saved policy ·", StringComparison.Ordinal) == true),
                "The saved CPU policy did not reach the details panel.");
    }

    internal void Find()
    {
        Press(Key.F, PhysicalKey.F, Chord);
        Expect(Field<Control>("search").IsVisible, "Find did not open.");
    }

    internal void Width(int width)
    {
        Window.Width = width;
        TourCapture.Pump(Window);
        Expect(Window.MinWidth <= width && Math.Abs(Window.ClientSize.Width - width) < 1,
            $"The window is {Window.ClientSize.Width} wide and at least {Window.MinWidth}.");
    }

    internal void Notice(NoticeSeverity severity, string text, NoticeAction? action = null)
    {
        Window.Notify(text, severity, action);
        TourCapture.Pump(Window);
        Find<TextBlock>(block => block.Text == text && block.IsEffectivelyVisible);
    }

    internal void NoticeHistory()
    {
        Window.Notify("Terminal text kept for 24 hours.", NoticeSeverity.Success);
        Window.Notify("The saved terminal belongs to another host.", NoticeSeverity.Warning);
        Window.Notify("Could not remove the kept text.", NoticeSeverity.Failure);
        Window.Notify("No kept text for this session.", NoticeSeverity.Information);
        Click("NoticeHistory");
        TourCapture.Until(Window, () => Shows("No kept text for this session.", "NoticeList"),
            "The notice history did not open.");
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
}
