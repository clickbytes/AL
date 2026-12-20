using AL.Commands;

namespace AL.Desktop;

internal enum TerminalTextSizeAction { Increase, Decrease, Reset }

internal static class TerminalTextSize
{
    internal static int? OverrideAfter(TerminalTextSizeAction action, int current) => action switch
    {
        TerminalTextSizeAction.Increase => Math.Min(CapabilityRegistry.MaximumFontSize, current + 1),
        TerminalTextSizeAction.Decrease => Math.Max(CapabilityRegistry.MinimumFontSize, current - 1),
        TerminalTextSizeAction.Reset => null,
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
}
