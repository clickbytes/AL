using Avalonia.Input;

namespace AL.Desktop;

internal static class TerminalInputGestureChecks
{
    internal static void Run()
    {
        Expect(Key.OemPlus, KeyModifiers.Control, TerminalTextSizeAction.Increase);
        Expect(Key.OemPlus, KeyModifiers.Control | KeyModifiers.Shift, TerminalTextSizeAction.Increase);
        Expect(Key.Add, KeyModifiers.Control, TerminalTextSizeAction.Increase);
        Expect(Key.OemMinus, KeyModifiers.Control, TerminalTextSizeAction.Decrease);
        Expect(Key.Subtract, KeyModifiers.Control, TerminalTextSizeAction.Decrease);
        Expect(Key.D0, KeyModifiers.Control, TerminalTextSizeAction.Reset);
        Expect(Key.NumPad0, KeyModifiers.Control, TerminalTextSizeAction.Reset);
        Expect(Key.OemPlus, KeyModifiers.Control | KeyModifiers.Alt, null);
        Expect(Key.D0, KeyModifiers.Control | KeyModifiers.Shift, null);
        Expect(Key.Subtract, KeyModifiers.Control | KeyModifiers.Meta, null);
        Expect(Key.A, KeyModifiers.Control, null);
        Expect(Key.OemMinus, KeyModifiers.None, null);
        double remainder = 0;
        ExpectSteps(0, TerminalInput.ConsumeWheelSteps(0.25, ref remainder));
        ExpectSteps(0, TerminalInput.ConsumeWheelSteps(0.5, ref remainder));
        ExpectSteps(1, TerminalInput.ConsumeWheelSteps(0.25, ref remainder));
        ExpectSteps(-2, TerminalInput.ConsumeWheelSteps(-2.25, ref remainder));
        ExpectSteps(0, TerminalInput.ConsumeWheelSteps(0.25, ref remainder));
        if (remainder != 0)
            throw new InvalidOperationException("Wheel deltas did not retain precise fractional remainder.");
        Console.WriteLine("PASS terminal text size keyboard gestures");
    }

    private static void Expect(Key key, KeyModifiers modifiers, TerminalTextSizeAction? expected)
    {
        if (TerminalInput.TextSizeAction(key, modifiers) != expected)
            throw new InvalidOperationException($"Unexpected text size gesture for {key} with {modifiers}.");
    }

    private static void ExpectSteps(int expected, int actual)
    {
        if (actual != expected)
            throw new InvalidOperationException($"Expected {expected} wheel steps, got {actual}.");
    }
}
