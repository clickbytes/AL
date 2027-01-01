using System.Text.Json.Serialization;

namespace AL.Commands;

public enum CapabilityKind { Integer, Choice, Action }

public enum CapabilityScope { Window, View }

public sealed record Capability(string Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CapabilityKind Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CapabilityScope Scope,
    int Minimum = 0, int Maximum = 0, IReadOnlyList<string>? Choices = null, bool IsReadOnly = false)
{
    public int? DefaultInteger { get; init; }
    public string? DefaultChoice { get; init; }
    public string? Unit { get; init; }
    public string? ReadPermission { get; init; }
    public string? WritePermission { get; init; }
    public string? ExecutePermission { get; init; }
}

public sealed class CapabilityRegistry
{
    public const string FontSize = "terminal.style.font.size";
    public const string InspectResources = "terminal.resources.inspect";
    public const string CpuLimit = "terminal.resources.cpu.limit";
    public const string ResourceRead = "terminal.resources.read";
    public const string ResourceWrite = "terminal.resources.write";
    public const string Theme = "terminal.style.theme";
    public const string NewSession = "terminal.session.new";
    public const string DetachSession = "terminal.session.detach";
    public const string EndSession = "terminal.session.end";
    public const string SplitView = "terminal.view.split";
    public const int DefaultFontSize = 15;
    public const int MinimumFontSize = 6;
    public const int MaximumFontSize = 72;
    public const string DefaultTheme = "Carbon";
    public const string StyleRead = "terminal.style.read";
    public const string StyleWrite = "terminal.style.write";

    private readonly Dictionary<string, Capability> byId;
    public IReadOnlyList<Capability> Entries { get; }

    public CapabilityRegistry(IReadOnlyList<Capability> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var catalog = entries.Select(entry => entry.Choices is { } choices
            ? entry with { Choices = Array.AsReadOnly(choices.ToArray()) }
            : entry).ToArray();
        byId = catalog.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        Entries = Array.AsReadOnly(catalog);
    }

    private CapabilityRegistry(CapabilityRegistry fixedEntries, IEnumerable<Capability> actions)
    {
        Capability[] catalog = [.. fixedEntries.Entries, .. actions];
        byId = catalog.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        Entries = Array.AsReadOnly(catalog);
    }

    // The fixed entries are already frozen; a snapshot keeps the same instances, which history compares.
    internal CapabilityRegistry Extend(IEnumerable<Capability> actions) => new(this, actions);

    public Capability? Find(string id) => byId.GetValueOrDefault(id);

    public string ExportSchema() => CapabilitySchema.Export(Entries);

    public static CapabilityRegistry ForDesktop(IReadOnlyList<string> themes)
    {
        ArgumentNullException.ThrowIfNull(themes);
        var choices = themes.ToArray();
        if (choices.Any(string.IsNullOrWhiteSpace) ||
            choices.Distinct(StringComparer.Ordinal).Count() != choices.Length ||
            !choices.Contains(DefaultTheme, StringComparer.Ordinal))
            throw new ArgumentException("Expected unique theme names including Carbon.", nameof(themes));

        return new CapabilityRegistry(
        [
            new(FontSize, CapabilityKind.Integer, CapabilityScope.View, Minimum: MinimumFontSize, Maximum: MaximumFontSize)
            {
                DefaultInteger = DefaultFontSize,
                Unit = "dip",
                ReadPermission = StyleRead,
                WritePermission = StyleWrite,
            },
            new(Theme, CapabilityKind.Choice, CapabilityScope.Window, Choices: choices)
            {
                DefaultChoice = DefaultTheme,
                ReadPermission = StyleRead,
                WritePermission = StyleWrite,
            },
            // 0 removes the limit. The host accepts at most 40 % of the computer.
            new(CpuLimit, CapabilityKind.Integer, CapabilityScope.View, Minimum: 0, Maximum: 4000)
            {
                DefaultInteger = 500, Unit = "host_cpu_basis_points",
                ReadPermission = ResourceRead, WritePermission = ResourceWrite
            },
            Action(InspectResources, CapabilityScope.View),
            Action(NewSession, CapabilityScope.Window),
            Action(DetachSession, CapabilityScope.View),
            Action(EndSession, CapabilityScope.View),
            Action(SplitView, CapabilityScope.View),
        ]);
    }

    private static Capability Action(string id, CapabilityScope scope) =>
        new(id, CapabilityKind.Action, scope) { ExecutePermission = id };
}
