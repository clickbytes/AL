using AL.Commands;

internal static class ParserChecks
{
    internal static void Run()
    {
        const string font = CapabilityRegistry.FontSize;
        const string theme = CapabilityRegistry.Theme;
        const string action = CapabilityRegistry.NewSession;
        const string cpu = CapabilityRegistry.CpuLimit;
        const string inspect = CapabilityRegistry.InspectResources;
        const string readOnly = "terminal.test.readonly";
        var desktop = CapabilityRegistry.ForDesktop(["Carbon", "Midnight", "Name \"with quotes\" and \\ slash"]);
        var registry = new CapabilityRegistry([.. desktop.Entries,
            new(readOnly, CapabilityKind.Integer, CapabilityScope.View, Minimum: 1, Maximum: 2, IsReadOnly: true)]);

        AlcPlan Parse(string text) => AlcParser.Parse(text, registry);

        static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
        }

        void Reject(string text, string expected)
        {
            try { Parse(text); }
            catch (AlcParseException error) when (error.Message == expected) { return; }
            throw new InvalidOperationException($"Expected rejection: {expected}");
        }

        Check(Parse($" \t{font}\t ") is { Intent: AlcIntent.Read, Value: null, Capability.Scope: CapabilityScope.View }, "font read");
        Check(Parse($"{font} = 16") is { Intent: AlcIntent.Write, Value: 16, Capability.Scope: CapabilityScope.View }, "font write");
        Check(Parse($"{font}=6").Value is 6 && Parse($"{font}=72").Value is 72, "range endpoints");
        Check(Parse($"{theme} = \"Midnight\"") is { Intent: AlcIntent.Write, Value: "Midnight", Capability.Scope: CapabilityScope.Window }, "theme write");
        Check(Parse($"{theme}=\"Name \\\"with quotes\\\" and \\\\ slash\"").Value is "Name \"with quotes\" and \\ slash", "escapes");
        Check(Parse(action) is { Intent: AlcIntent.Invoke, Value: null, Capability.Kind: CapabilityKind.Action }, "invoke");
        Check(Parse(cpu) is { Intent: AlcIntent.Read, Capability.Scope: CapabilityScope.View }, "CPU limit read");
        Check(Parse($"{cpu} = 100") is { Intent: AlcIntent.Write, Value: 100 }, "CPU limit write");
        Check(Parse($"{cpu} = 0").Value is 0 && Parse($"{cpu} = 4000").Value is 4000, "CPU limit removal and most");
        Check(Parse(inspect) is { Intent: AlcIntent.Invoke, Capability.Scope: CapabilityScope.View }, "resource inspection");
        Check(Parse(readOnly).Intent == AlcIntent.Read, "read-only read");
        Check(Parse(font.PadRight(AlcParser.MaximumLength)).Intent == AlcIntent.Read, "at length limit");

        Check(AlcParser.IsIdentifier(font) && AlcParser.IsIdentifier("agent.claude.p0123"), "identifier");
        Check(!AlcParser.IsIdentifier($" {font}") && !AlcParser.IsIdentifier($"{font} ") && !AlcParser.IsIdentifier("a.") &&
            !AlcParser.IsIdentifier("a.1") && !AlcParser.IsIdentifier(""), "not an identifier");

        Reject(font.PadRight(AlcParser.MaximumLength + 1), "Command is too long.");
        Reject("terminal.style.font", "Unknown command.");
        Reject("terminal..style", "Expected a command name.");
        Reject("", "Expected a command name.");
        Reject("Get-Process", "Unknown command.");
        Reject("cmd /c echo test", "Unknown command.");
        Reject($"{action} = 1", "This command takes no value.");
        Reject($"{cpu} = -1", "Integer value is outside the permitted range.");
        Reject($"{cpu} = 4001", "Integer value is outside the permitted range.");
        Reject($"{inspect} = 1", "This command takes no value.");
        Reject($"{readOnly} = 1", "This command takes no value.");
        Reject($"{action} arg", "Expected '=' or the end of the command.");
        Reject($"{font} = 16; {action}", "Expected the end of the command.");
        Reject($"{font} = 16\n{action}", "Expected the end of the command.");
        Reject($"{font} = 16 | echo test", "Expected the end of the command.");
        Reject($"{font} = 16ms", "Expected the end of the command.");
        Reject($"{font} = -1", "Integer value is outside the permitted range.");
        Reject($"{font} = 73", "Integer value is outside the permitted range.");
        Reject($"{font} = 2147483648", "Expected a 32-bit integer.");
        Reject($"{font} = \"16\"", "Expected a 32-bit integer.");
        Reject($"{theme} = 16", "Expected a quoted choice.");
        Reject($"{theme} = \"Unknown\"", "Unknown choice.");
        Reject($"{theme} = \"Midnight", "Unterminated quoted choice.");
        Reject($"{theme} = \"Mid\\nnight\"", "Invalid escape in quoted choice.");
        Reject($"{theme} = \"Mid\nnight\"", "Control character in quoted choice.");
        Console.WriteLine("PASS ALC reads, writes, invocations, scope, escapes and bounded rejection");
    }
}
