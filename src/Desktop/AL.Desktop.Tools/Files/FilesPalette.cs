using Avalonia.Media;

namespace AL.Desktop;

internal sealed record FilesPalette(IBrush Text, IBrush Muted, IBrush Accent, IBrush Border,
    IBrush Surface, IBrush Background, IBrush Selected);
