using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

/// <summary>The visible buttons and texts of the views of one state, as sorted tables that compare line by line.</summary>
internal sealed partial class TourTables
{
    private readonly List<string> controls = [];
    private readonly List<string> texts = [];

    internal void Add(string view, Window window)
    {
        var visible = window.GetVisualDescendants().OfType<Control>().Where(Shown).ToArray();
        foreach (var button in visible.OfType<Button>()
                     .Where(button => !button.GetVisualAncestors().Any(parent => parent is ScrollBar)))
        {
            var text = button.Content as string ?? string.Join(" ", button.GetVisualDescendants().OfType<TextBlock>()
                .Where(Shown).Select(block => block.Text));
            controls.Add(Row(view, button.Name, text, ToolTip.GetTip(button)?.ToString(),
                AutomationProperties.GetName(button), Size(button.Bounds.Width), Size(button.Bounds.Height)));
        }
        foreach (var text in visible.Select(control => control switch
                 {
                     TextBlock block => block.Text,
                     TextBox box => box.Text,
                     _ => null
                 }))
            if (!string.IsNullOrWhiteSpace(text)) texts.Add(Row(view, text));
    }

    internal void Write(string folder, string state)
    {
        Write(Path.Combine(folder, state + "-controls.tsv"), "view\tname\ttext\ttooltip\tautomation name\twidth\theight", controls);
        Write(Path.Combine(folder, state + "-texts.tsv"), "view\ttext", texts);
    }

    private static void Write(string file, string header, List<string> rows) =>
        File.WriteAllText(file, string.Join('\n', rows.Order(StringComparer.Ordinal).Prepend(header)) + "\n");

    private static bool Shown(Control control) =>
        control.IsEffectivelyVisible && control.Bounds is { Width: > 0, Height: > 0 } &&
        control.GetSelfAndVisualAncestors().All(item => item.Opacity > 0);

    private static string Size(double value) => value.ToString("0", CultureInfo.InvariantCulture);

    // Identifiers differ from run to run.
    private static string Row(params string?[] cells) => string.Join('\t', cells.Select(cell =>
        Identifier().Replace(cell ?? "", "*").ReplaceLineEndings("\\n").Replace('\t', ' ')));

    [GeneratedRegex("[0-9a-fA-F]{32}|[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")]
    private static partial Regex Identifier();
}
