using AL.Desktop;

internal static class CloseRuleChecks
{
    internal static void Run()
    {
        // Read-only, shown elsewhere, idle (null when the host cannot tell), decision.
        (bool ReadOnly, bool Elsewhere, bool? Idle, CloseDecision Expected)[] table =
        [
            (false, false, true, CloseDecision.End),
            (false, false, false, CloseDecision.Ask),
            (false, false, null, CloseDecision.Ask),
            (false, true, true, CloseDecision.Remove),
            (false, true, false, CloseDecision.Remove),
            (false, true, null, CloseDecision.Remove),
            (true, false, true, CloseDecision.Remove),
            (true, false, false, CloseDecision.Remove),
            (true, false, null, CloseDecision.Remove),
            (true, true, true, CloseDecision.Remove),
            (true, true, false, CloseDecision.Remove),
            (true, true, null, CloseDecision.Remove)
        ];
        foreach (var (readOnly, elsewhere, idle, expected) in table)
        {
            var decided = CloseRule.Decide(readOnly, elsewhere, idle);
            if (decided != expected)
                throw new InvalidOperationException(
                    $"read-only={readOnly} elsewhere={elsewhere} idle={idle}: {decided}, expected {expected}.");
        }
        Console.WriteLine("PASS close rule: all twelve cases, and unknown is never idle");
    }
}
