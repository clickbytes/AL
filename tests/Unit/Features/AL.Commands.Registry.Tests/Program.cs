using System.Text.Json;
using AL.Commands;

// Desktop also checks the actual view catalog against the schema.
string[] themes = ["Carbon", "Midnight", "Arctic", "Forest", "Ember", "Paper", "Contrast", "OLED"];
var registry = CapabilityRegistry.ForDesktop(themes);
if (args is ["--schema"])
{
    Console.WriteLine(registry.ExportSchema());
    return;
}

Check(registry.Entries.Count == 8, "eight desktop capabilities");
Check(registry.Find(CapabilityRegistry.FontSize) is
    {
        Kind: CapabilityKind.Integer,
        Scope: CapabilityScope.View,
        Minimum: 6,
        Maximum: 72,
        DefaultInteger: CapabilityRegistry.DefaultFontSize,
        ReadPermission: CapabilityRegistry.StyleRead,
        WritePermission: CapabilityRegistry.StyleWrite,
    }, "font size contract");
var themeCapability = registry.Find(CapabilityRegistry.Theme);
Check(themeCapability is
    {
        Kind: CapabilityKind.Choice,
        Scope: CapabilityScope.Window,
        Choices: { Count: 8 },
        DefaultChoice: CapabilityRegistry.DefaultTheme,
    } && themeCapability.Choices.SequenceEqual(themes), "theme choices preserve caller order");
Check(registry.Find(CapabilityRegistry.CpuLimit) is
    {
        Kind: CapabilityKind.Integer,
        Scope: CapabilityScope.View,
        Minimum: 0,
        Maximum: 4000,
        DefaultInteger: 500,
        Unit: "host_cpu_basis_points",
        ReadPermission: CapabilityRegistry.ResourceRead,
        WritePermission: CapabilityRegistry.ResourceWrite,
    }, "CPU limit contract");
Check(registry.Find(CapabilityRegistry.InspectResources) is
    { Kind: CapabilityKind.Action, Scope: CapabilityScope.View, ExecutePermission: CapabilityRegistry.InspectResources },
    "resource inspector contract");
themes[0] = "Modified";
Check(themeCapability?.Choices?[0] == CapabilityRegistry.DefaultTheme, "theme choices snapshot");
Check(registry.Find("Terminal.Style.Theme") is null && registry.Find("unknown") is null, "exact lookup");
Check(registry.Entries.Where(entry => entry.Kind == CapabilityKind.Action)
    .All(entry => entry.ExecutePermission == entry.Id), "explicit action permissions");

var removed = new CapabilityRegistry(registry.Entries.Where(entry => entry.Id != CapabilityRegistry.SplitView).ToArray());
Check(removed.Find(CapabilityRegistry.SplitView) is null && removed.Entries.Count == 7, "removed action lookup");

var exported = registry.ExportSchema();
var checkedIn = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IT-0012-capabilities.json"));
Check(checkedIn.ReplaceLineEndings("\n").TrimEnd() == exported.ReplaceLineEndings("\n"), "generated schema is current");
using var schema = JsonDocument.Parse(exported);
var root = schema.RootElement;
Check(root.GetProperty("version").GetInt32() == 1, "schema version");
var entries = root.GetProperty("capabilities").EnumerateArray().ToArray();
Check(entries.Select(entry => entry.GetProperty("id").GetString()).SequenceEqual(registry.Entries.Select(entry => entry.Id)),
    "schema uses registry declarations and order");
Check(entries[0].GetProperty("kind").GetString() == nameof(CapabilityKind.Integer) &&
    entries[1].GetProperty("scope").GetString() == nameof(CapabilityScope.Window), "schema preserves zero-valued enum metadata");
Check(entries[1].GetProperty("choices").GetArrayLength() == themeCapability?.Choices?.Count, "schema theme choices");
Check(!JsonSerializer.IsReflectionEnabledByDefault, "schema exports with reflection disabled");
await DispatcherChecks.RunAsync(registry);
HistoryChecks.Run(registry);
CatalogChecks.Run(registry);
Console.WriteLine("Capability registry, schema, dispatcher and in-memory history checks passed.");

static void Check(bool success, string name)
{
    if (!success) throw new InvalidOperationException(name);
}
