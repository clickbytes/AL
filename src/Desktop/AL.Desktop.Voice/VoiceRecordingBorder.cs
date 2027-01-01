using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

// The level is measured by the worker. A slower release softens short gaps between syllables.
internal sealed class VoiceRecordingBorder : Border
{
    private readonly SolidColorBrush stroke = new();
    private readonly bool reduced;
    private readonly bool light;
    private double level;

    internal VoiceRecordingBorder(bool light, bool reduced)
    {
        this.light = light;
        this.reduced = reduced;
        Name = "VoiceRecordingBorder";
        IsVisible = IsHitTestVisible = false;
        BorderThickness = new Thickness(2);
        BorderBrush = stroke;
    }

    internal void Begin()
    {
        level = 0;
        stroke.Color = Tone(reduced ? 1 : 0);
    }

    internal void ShowLevel(int percent)
    {
        if (reduced) return;
        // LevelMeter sends 80 ms RMS readings on a linear -60 to 0 dBFS scale.
        // Leave a steady red floor for room noise and reserve full red for loud speech.
        var dbfs = -60 + percent * .6;
        var input = Math.Clamp((dbfs + 52) / 44, 0, 1);
        level += (input - level) * (input > level ? .65 : .18);
        stroke.Color = Tone(level);
    }

    private Color Tone(double strength) => light
        ? Color.FromRgb((byte)(176 + 48 * strength), (byte)(70 - 64 * strength), (byte)(83 - 52 * strength))
        : Color.FromRgb((byte)(159 + 96 * strength), (byte)(42 + 14 * strength), (byte)(58 + 12 * strength));
}
