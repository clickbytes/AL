using System.Diagnostics;
using System.Text;

namespace AL.Desktop;

/// <summary>Counts the reported failures, so that a test run can fail on one that no check declared.</summary>
internal sealed class FailureLedger
{
    // A long-running application must not collect failures without end.
    private const int Kept = 20;
    private readonly Lock gate = new();
    private readonly List<(string Operation, Type Type)> expected = [];
    private readonly List<string> unexpected = [];

    internal int Received { get; private set; }
    private int undeclared;

    /// <summary>Declares one failure that a check is about to cause on purpose.</summary>
    internal void Expect(string operation, Type type)
    {
        lock (gate) expected.Add((operation, type));
    }

    internal void Receive(string operation, Exception failure)
    {
        lock (gate)
        {
            Received++;
            if (expected.Remove((operation, failure.GetType()))) return;
            undeclared++;
            if (unexpected.Count < Kept) unexpected.Add(Describe(operation, failure));
        }
    }

    /// <summary>Null when every failure was declared and every declared failure arrived.</summary>
    internal string? Problems()
    {
        lock (gate)
        {
            if (undeclared == 0 && expected.Count == 0) return null;
            var text = new StringBuilder();
            if (undeclared > 0) text.AppendLine($"Unexpected failures: {undeclared}");
            foreach (var failure in unexpected) text.AppendLine(failure);
            foreach (var (operation, type) in expected)
                text.AppendLine($"Missing expected failure: {operation}: {type.FullName}");
            return text.ToString();
        }
    }

    // Without messages: they can contain terminal input, clipboard text, or local paths.
    private static string Describe(string operation, Exception failure)
    {
        var text = new StringBuilder(operation).Append(": ");
        for (var cause = failure; cause is not null; cause = cause.InnerException)
        {
            if (cause != failure) text.Append("caused by: ");
            text.AppendLine(cause.GetType().FullName);
            text.Append(new StackTrace(cause, fNeedFileInfo: false).ToString());
        }
        return text.ToString();
    }
}
