using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

/// <summary>The rows of one view for the two tables.</summary>
internal sealed record TourRows(IReadOnlyList<string> Controls, IReadOnlyList<string> Texts);

/// <summary>The visible buttons and texts of the views of one state, as sorted tables that compare line by line.</summary>
internal sealed partial class TourTables(Func<string, string> hide)
{
    private readonly List<string> controls = [];
    private readonly List<string> texts = [];

    /// <summary>Reads the window while it is open.</summary>
    internal TourRows Read(string view, Window window)
    {
        var visible = window.GetVisualDescendants().OfType<Control>().Where(Shown).ToArray();
        var buttons = visible.OfType<Button>()
            .Where(button => !button.GetVisualAncestors().Any(parent => parent is ScrollBar))
            .Select(button => Row(view, button.Name, Caption(button), Tip(button),
                AutomationProperties.GetName(button), Size(button.Bounds.Width), Size(button.Bounds.Height)));
        var shown = visible.SelectMany(control => new (string Kind, string? Text)[]
            {
                ("text", control switch { TextBlock block => block.Text, TextBox box => box.Text, _ => null }),
                ("tooltip", Tip(control)),
                ("name", AutomationProperties.GetName(control))
            })
            .Where(item => !string.IsNullOrWhiteSpace(item.Text))
            .Select(item => Row(view, item.Kind, item.Text));
        return new(buttons.ToArray(), shown.ToArray());
    }

    internal void Add(TourRows rows)
    {
        controls.AddRange(rows.Controls);
        texts.AddRange(rows.Texts);
    }

    internal void Write(string folder, string state)
    {
        Write(Path.Combine(folder, state + "-controls.tsv"), "view\tname\ttext\ttooltip\tautomation name\twidth\theight", controls);
        Write(Path.Combine(folder, state + "-texts.tsv"), "view\tkind\ttext", texts);
    }

    private static void Write(string file, string header, List<string> rows) =>
        File.WriteAllText(file, string.Join('\n', rows.Order(StringComparer.Ordinal).Prepend(header)) + "\n");

    private static string Caption(Button button) => button.Content as string ?? string.Join(" ",
        button.GetVisualDescendants().OfType<TextBlock>().Where(Shown).Select(block => block.Text));

    private static string? Tip(Control control) => ToolTip.GetTip(control) switch
    {
        string tip => tip,
        TextBlock block => block.Text,
        _ => null
    };

    private static bool Shown(Control control) =>
        control.IsEffectivelyVisible && control.Bounds is { Width: > 0, Height: > 0 } &&
        control.GetSelfAndVisualAncestors().All(item => item.Opacity > 0);

    private static string Size(double value) => value.ToString("0", CultureInfo.InvariantCulture);

    // The data folder and identifiers differ from run to run.
    private string Row(params string?[] cells) => string.Join('\t', cells.Select(cell =>
        Identifier().Replace(hide(cell ?? ""), "*").ReplaceLineEndings("\\n").Replace('\t', ' ')));

    [GeneratedRegex("[0-9a-fA-F]{32}|[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")]
    private static partial Regex Identifier();
}
