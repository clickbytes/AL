using System.Text;
using System.Text.RegularExpressions;

namespace AL.PtyProbe;

internal sealed record StepReply(int Error, int Committed, int Reserved, int Free,
    string Before, string After)
{
    internal static StepReply Receive(Capture output, int offset, int sequence, string phase, int attempt)
    {
        string suffix = $":WAIT#{sequence}#";
        output.Expect(suffix, offset);
        var text = Encoding.ASCII.GetString(output.Snapshot().AsSpan(offset));
        string pattern = $@"EV:{phase}:{attempt}:(\d+):(\d+):(\d+):(\d+):([RC-]):([RC-]){suffix}";
        var rows = Regex.Matches(text, pattern).Select(m => m.Value).Distinct().ToList();
        if (rows.Count != 1) throw new InvalidDataException($"Missing or conflicting response {sequence}");
        var fields = rows[0].Split(':');
        return new(int.Parse(fields[3]), int.Parse(fields[4]), int.Parse(fields[5]),
            int.Parse(fields[6]), fields[7], fields[8]);
    }
}
