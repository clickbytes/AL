using System.Globalization;
using System.Numerics;
using System.Text;

namespace AL.Desktop;

internal sealed record StressParseResult(StressSpec? Spec, string? Error);

// Command line of the helper: --dev-stress <cpu|memory|processes|idle> --seconds N [--percent N|--mib N|--count N]
// --run ID [--dir HEX]. The directory travels as hex so no shell has to quote it.
internal static class StressArguments
{
    internal const string Flag = "--dev-stress";

    internal static string[] Serialize(StressSpec spec)
    {
        var list = new List<string> { Flag, spec.Kind.ToString().ToLowerInvariant() };
        void Add(string name, int value) { list.Add(name); list.Add(value.ToString(CultureInfo.InvariantCulture)); }
        switch (spec.Kind)
        {
            case StressKind.Cpu: Add("--percent", spec.Percent); break;
            case StressKind.Memory: Add("--mib", spec.Mib); break;
            case StressKind.Processes: Add("--count", spec.Count); break;
        }
        Add("--seconds", spec.Seconds);
        list.Add("--run");
        list.Add(spec.RunId);
        if (spec.StopDirectory is { Length: > 0 } directory)
        {
            list.Add("--dir");
            list.Add(Convert.ToHexString(Encoding.UTF8.GetBytes(directory)));
        }
        return [.. list];
    }

    internal static StressParseResult Parse(IReadOnlyList<string> args)
    {
        if (args.Count < 2 || args[0] != Flag) return Fail($"expected {Flag} <kind>");
        if (!Enum.TryParse<StressKind>(args[1], true, out var kind) || !Enum.IsDefined(kind))
            return Fail($"unknown kind '{args[1]}'");
        var values = new Dictionary<string, string>();
        for (var index = 2; index < args.Count; index += 2)
        {
            var name = args[index];
            if (index + 1 >= args.Count) return Fail($"{name} needs a value");
            if (!Allowed(kind).Contains(name)) return Fail($"{name} is not valid for {args[1]}");
            if (!values.TryAdd(name, args[index + 1])) return Fail($"{name} given twice");
        }
        foreach (var required in Required(kind))
            if (!values.ContainsKey(required)) return Fail($"missing {required}");

        var run = values["--run"];
        if (!ValidRunId(run)) return Fail($"run id must be 1-{StressCeilings.RunIdLength} letters, digits, '-' or '_'");
        string? directory = null;
        if (values.TryGetValue("--dir", out var hex) && !TryDirectory(hex, out directory))
            return Fail("--dir is not a hex-encoded absolute path");
        if (!TryNumber("seconds", values["--seconds"], StressCeilings.Seconds, "s", out var seconds, out var error))
            return Fail(error);
        int percent = 0, mib = 0, count = 0;
        if (kind == StressKind.Cpu && !TryNumber("percent", values["--percent"], StressCeilings.Percent, "% of the host", out percent, out error)) return Fail(error);
        if (kind == StressKind.Memory && !TryNumber("memory", values["--mib"], StressCeilings.Mib, " MiB", out mib, out error)) return Fail(error);
        if (kind == StressKind.Processes && !TryNumber("process count", values["--count"], StressCeilings.Processes, "", out count, out error)) return Fail(error);
        return new(new StressSpec(kind, run, seconds, percent, mib, count, directory), null);
    }

    internal static bool ValidRunId(string? id) =>
        id is { Length: > 0 and <= StressCeilings.RunIdLength } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static StressParseResult Fail(string error) => new(null, error);

    private static string[] Allowed(StressKind kind) => kind switch
    {
        StressKind.Cpu => ["--percent", "--seconds", "--run", "--dir"],
        StressKind.Memory => ["--mib", "--seconds", "--run", "--dir"],
        StressKind.Processes => ["--count", "--seconds", "--run", "--dir"],
        _ => ["--seconds", "--run", "--dir"]
    };

    private static string[] Required(StressKind kind) => kind switch
    {
        StressKind.Cpu => ["--percent", "--seconds", "--run"],
        StressKind.Memory => ["--mib", "--seconds", "--run"],
        StressKind.Processes => ["--count", "--seconds", "--run"],
        _ => ["--seconds", "--run"]
    };

    private static bool TryNumber(string label, string text, int ceiling, string unit, out int value, out string error)
    {
        value = 0;
        error = "";
        if (!BigInteger.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed))
        {
            error = $"{label} must be a whole number, got '{text}'";
            return false;
        }
        if (parsed > ceiling)
        {
            error = $"{label} {parsed}{unit} exceeds the ceiling of {ceiling}{unit}";
            return false;
        }
        if (parsed < 1)
        {
            error = $"{label} must be at least 1, got {parsed}";
            return false;
        }
        value = (int)parsed;
        return true;
    }

    private static bool TryDirectory(string hex, out string? directory)
    {
        directory = null;
        if (hex.Length is 0 or > 1040 || hex.Length % 2 != 0 || !hex.All(char.IsAsciiHexDigit)) return false;
        var path = Encoding.UTF8.GetString(Convert.FromHexString(hex));
        if (!Path.IsPathRooted(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return false;
        directory = path;
        return true;
    }
}
