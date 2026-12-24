using AL.Extensions;

namespace AL.Desktop;

internal static class ExtensionPalette
{
    internal static IEnumerable<WorkspaceCommand> Operations(IEnumerable<ExtensionPackage> packages, Func<Task> inspect) =>
        packages.SelectMany(package => package.Registration.Capabilities, (package, capability) =>
            new WorkspaceCommand($"Inspect extension operation · {capability.Id}", "", inspect,
                Target: package.Registration.Name,
                // Two extensions may use one operation name.
                Id: $"extension.inspect/{package.Registration.Id}/{capability.Id}"));
}
