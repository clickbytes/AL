using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace AL.Desktop;

internal sealed class SettingsLayout : Grid
{
    private readonly StackPanel navigation;
    private readonly ScrollEdgeShadows editor;
    private readonly ScrollViewer preview;
    private readonly StackPanel actions;

    internal SettingsLayout(StackPanel navigation, ScrollViewer editor, ScrollViewer preview, StackPanel actions)
    {
        this.navigation = navigation;
        this.editor = new ScrollEdgeShadows(editor);
        this.preview = preview;
        this.actions = actions;
        Children.Add(navigation);
        Children.Add(this.editor);
        Children.Add(preview);
        Children.Add(actions);
        Arrange(1040, true);
    }

    internal void Arrange(double width, bool showPreview)
    {
        var narrow = width < 640;
        var stacked = width < 940;
        ColumnDefinitions = new ColumnDefinitions(narrow ? "*" : stacked
            ? "200,*" : showPreview ? "200,*,360" : "200,*,0");
        RowDefinitions = new RowDefinitions(narrow ? "Auto,*,Auto,Auto" : stacked ? "*,Auto,Auto" : "*,Auto");
        Grid.SetRow(navigation, 0);
        Grid.SetColumn(navigation, 0);
        Grid.SetRow(editor, narrow ? 1 : 0);
        Grid.SetColumn(editor, narrow ? 0 : 1);
        Grid.SetRow(preview, narrow ? 2 : stacked ? 1 : 0);
        Grid.SetColumn(preview, narrow ? 0 : stacked ? 1 : 2);
        Grid.SetRow(actions, narrow ? 3 : stacked ? 2 : 1);
        Grid.SetColumn(actions, 0);
        Grid.SetColumnSpan(actions, narrow ? 1 : stacked ? 2 : 3);
    }
}
