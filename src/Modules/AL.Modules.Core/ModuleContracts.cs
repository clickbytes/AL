namespace AL.Runtime.Composition;

internal sealed record ModuleDescriptor(
    string Id, string Version, string[] DependsOn, string[] Requires, string[] Provides);

internal interface IModuleLifetime
{
    ValueTask StartAsync(CancellationToken ct);

    // Called once for each created instance, even if cancellation prevented
    // StartAsync or startup failed after partial initialization.
    ValueTask StopAsync(CancellationToken ct);
}

internal sealed record Registration(ModuleDescriptor Descriptor, Func<IModuleLifetime> Create);

internal sealed record ModuleStatus(string Id, string Version, string State);
