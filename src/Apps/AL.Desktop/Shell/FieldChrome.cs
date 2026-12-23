using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Styling;

namespace AL.Desktop;

// Size of text fields, lists, check boxes and numbers in every window. Colours come from ThemeColors.ApplyFields.
internal static class FieldChrome
{
    private const double CheckBoxSide = 16;
    private const double SpinButtonWidth = 24;
    private static readonly Thickness Inset = new(8, 4);

    internal static void Install(Application application)
    {
        TextBoxes(application.Styles);
        DropDowns(application.Styles);
        Numbers(application.Styles);
        CheckBoxes(application.Styles);
    }

    private static void TextBoxes(Styles styles)
    {
        styles.Add(Field(selector => selector.OfType<TextBox>(),
            new Setter(TemplatedControl.PaddingProperty, Inset),
            new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center)));
        styles.Add(Rule(selector => selector.OfType<TextBox>().PropertyEquals(TextBox.AcceptsReturnProperty, true),
            new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Top)));
    }

    private static void DropDowns(Styles styles)
    {
        styles.Add(Field(selector => selector.OfType<ComboBox>(),
            new Setter(TemplatedControl.PaddingProperty, new Thickness(8, 4, 0, 4)),
            new Setter(ComboBox.VerticalContentAlignmentProperty, VerticalAlignment.Center)));
        styles.Add(Rule(selector => selector.OfType<ComboBoxItem>(),
            new Setter(TemplatedControl.PaddingProperty, Inset)));
    }

    private static void Numbers(Styles styles)
    {
        styles.Add(Field(selector => selector.OfType<NumericUpDown>(),
            new Setter(TemplatedControl.PaddingProperty, Inset)));
        // The parts have their own 32 px minimum, which would make the number taller than the other fields.
        styles.Add(Rule(selector => selector.OfType<NumericUpDown>().Template().OfType<ButtonSpinner>(),
            new Setter(Layoutable.MinHeightProperty, 0d)));
        styles.Add(Rule(selector => selector.OfType<NumericUpDown>().Template().OfType<TextBox>(),
            new Setter(Layoutable.MinHeightProperty, 0d)));
        styles.Add(Rule(selector => selector.OfType<ButtonSpinner>().Template().OfType<RepeatButton>(),
            new Setter(Layoutable.MinWidthProperty, SpinButtonWidth)));
    }

    private static void CheckBoxes(Styles styles)
    {
        styles.Add(Field(selector => selector.OfType<CheckBox>(),
            new Setter(CheckBox.VerticalContentAlignmentProperty, VerticalAlignment.Center)));
        // The template sets these sizes itself. Only a conditional selector ranks above template values.
        styles.Add(Rule(selector => Conditional(selector.OfType<CheckBox>().Template().OfType<Grid>().Name("RootGrid")
                .Child().OfType<Grid>()),
            new Setter(Layoutable.HeightProperty, (double)WorkspaceStyle.FieldHeight)));
        styles.Add(Rule(selector => Conditional(selector.OfType<CheckBox>().Template().OfType<Border>().Name("NormalRectangle")),
            new Setter(Layoutable.WidthProperty, CheckBoxSide),
            new Setter(Layoutable.HeightProperty, CheckBoxSide)));
        styles.Add(Rule(selector => Conditional(selector.OfType<CheckBox>().Template().OfType<Viewbox>()),
            new Setter(Layoutable.WidthProperty, CheckBoxSide),
            new Setter(Layoutable.HeightProperty, CheckBoxSide)));
    }

    private static Selector Conditional(Selector selector) => selector.Not(other => other.Class("template-size"));

    private static Style Field(Func<Selector?, Selector> selector, params Setter[] setters)
    {
        var style = Rule(selector, setters);
        style.Setters.Add(new Setter(Layoutable.MinHeightProperty, (double)WorkspaceStyle.FieldHeight));
        style.Setters.Add(new Setter(TemplatedControl.FontSizeProperty, (double)WorkspaceStyle.FontSize));
        return style;
    }

    private static Style Rule(Func<Selector?, Selector> selector, params Setter[] setters)
    {
        var style = new Style(selector);
        foreach (var setter in setters) style.Setters.Add(setter);
        return style;
    }
}
