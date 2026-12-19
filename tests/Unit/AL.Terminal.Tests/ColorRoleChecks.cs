using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AL.Session.Contracts;
using AL.Terminal;

internal static class ColorRoleChecks
{
    internal static void Run()
    {
        using var screen = new TerminalScreen(10, 2);
        screen.Feed("A"u8);
        var defaults = screen.Snapshot(-1).Runs[0];
        Require(defaults.ForegroundDefault == TerminalDefaultColor.Foreground &&
            defaults.BackgroundDefault == TerminalDefaultColor.Background, "default roles");

        var fg = defaults.Foreground;
        var bg = defaults.Background;
        var explicitColors = $"[38;2;{fg >> 16};{(fg >> 8) & 255};{fg & 255};" +
            $"48;2;{bg >> 16};{(bg >> 8) & 255};{bg & 255}mB[0;7mC";
        screen.Feed(Encoding.UTF8.GetBytes(explicitColors));
        var runs = screen.Snapshot(-1).Runs;
        var explicitRun = runs.Single(run => run.Text == "B");
        Require(explicitRun.Foreground == fg && explicitRun.Background == bg &&
            explicitRun.ForegroundDefault == TerminalDefaultColor.None &&
            explicitRun.BackgroundDefault == TerminalDefaultColor.None, "explicit colors matching defaults");
        var inverseRun = runs.Single(run => run.Text == "C");
        Require(inverseRun.Foreground == bg && inverseRun.Background == fg &&
            inverseRun.ForegroundDefault == TerminalDefaultColor.Background &&
            inverseRun.BackgroundDefault == TerminalDefaultColor.Foreground, "inverse roles");

        const string oldJson = """{"Row":0,"Column":0,"Text":"A","Foreground":1,"Background":2,"Style":1,"CellWidths":null}""";
        var jsonType = ColorRoleJson.Default.TerminalRun;
        var oldRun = JsonSerializer.Deserialize(oldJson, jsonType);
        Require(oldRun is { ForegroundDefault: TerminalDefaultColor.None, BackgroundDefault: TerminalDefaultColor.None },
            "legacy wire defaults");
        var newJson = JsonSerializer.Serialize(inverseRun, jsonType);
        using var document = JsonDocument.Parse(newJson);
        Require(document.RootElement.EnumerateObject().Count() == 7 &&
            JsonSerializer.Deserialize(newJson, jsonType) == inverseRun, "unchanged wire shape and round trip");
        Console.WriteLine("PASS default color roles, explicit RGB, inverse, and legacy wire shape");
    }

    private static void Require(bool condition, string check)
    {
        if (!condition)
            throw new InvalidOperationException(check);
    }
}

[JsonSerializable(typeof(TerminalRun))]
internal partial class ColorRoleJson : JsonSerializerContext;
