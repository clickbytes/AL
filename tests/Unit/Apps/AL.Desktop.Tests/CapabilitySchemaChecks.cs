using AL.Desktop;

internal static class CapabilitySchemaChecks
{
    internal static void Run()
    {
        var themeRegistry = AL.Commands.CapabilityRegistry.ForDesktop(TerminalTheme.All.Select(t => t.Name).ToArray());
        var expectedSchema = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IT-0012-capabilities.json"));
        if (expectedSchema.ReplaceLineEndings("\n").TrimEnd() != themeRegistry.ExportSchema().ReplaceLineEndings("\n"))
            throw new InvalidOperationException("The Desktop theme catalog differs from the published command schema.");
    }
}
