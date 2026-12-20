using System.Text;

namespace AL.Desktop;

// Facts collected by the window for a support-style report.
internal sealed record DiagnosticsInfo(
    string AppVersion, string Runtime, string Os, string Architecture, int Processors,
    double RenderScaling, int WindowWidth, int WindowHeight,
    string Theme, string UiFont, string TerminalFont, bool ReducedEffects, bool ReducedEffectsOverridden,
    bool DevMode, int Screens, int Panes, string DevDirectory, string Terminal);

internal static class DiagnosticsReport
{
    // One "Label: value" line per fact, in a stable order.
    internal static string Format(DiagnosticsInfo info)
    {
        var text = new StringBuilder();
        void Line(string label, string value) => text.Append(label).Append(": ").Append(value).Append('\n');
        Line("App", info.AppVersion);
        Line("Runtime", info.Runtime);
        Line("OS", $"{info.Os} ({info.Architecture})");
        Line("Processors", info.Processors.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Line("Scale", info.RenderScaling.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x");
        Line("Window", $"{info.WindowWidth}x{info.WindowHeight} DIP");
        Line("Theme", info.Theme);
        Line("UI font", info.UiFont);
        Line("Terminal font", info.TerminalFont);
        Line("Reduced effects", info.ReducedEffects ? info.ReducedEffectsOverridden ? "on (dev override)" : "on"
            : info.ReducedEffectsOverridden ? "off (dev override)" : "off");
        Line("Dev mode", info.DevMode ? "on" : "off");
        Line("Screens", info.Screens.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Line("Panes on screen", info.Panes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Line("Terminal", info.Terminal);
        Line("Dev folder", info.DevDirectory);
        return text.ToString();
    }
}
