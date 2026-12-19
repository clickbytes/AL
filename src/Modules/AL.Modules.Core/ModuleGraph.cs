namespace AL.Runtime.Composition;

internal static class ModuleGraph
{
    public static Registration[] Order(Registration[] registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        var modules = new Dictionary<string, Registration>(StringComparer.Ordinal);
        var providers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var registration in registrations)
        {
            if (registration?.Descriptor is not { } descriptor || registration.Create is null)
                throw new InvalidOperationException("Incomplete module registration.");

            DescriptorValidator.Validate(descriptor);
            if (!modules.TryAdd(descriptor.Id, registration))
                throw new InvalidOperationException($"Duplicate module '{descriptor.Id}'.");
            foreach (var capability in descriptor.Provides)
                if (!providers.TryAdd(capability, descriptor.Id))
                    throw new InvalidOperationException($"Multiple providers for '{capability}'.");
        }

        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<Registration>(registrations.Length);
        foreach (var registration in registrations)
            Visit(registration.Descriptor.Id);
        return result.ToArray();

        // The graph is small, trusted and statically registered. A requirement
        // adds an ordering edge even without a dependency on a specific ID.
        void Visit(string id)
        {
            if (ordered.Contains(id)) return;
            if (!modules.TryGetValue(id, out var module))
                throw new InvalidOperationException($"Missing module '{id}'.");
            if (!visiting.Add(id))
                throw new InvalidOperationException($"Dependency cycle at '{id}'.");

            foreach (var dependency in module.Descriptor.DependsOn)
                Visit(dependency);
            foreach (var capability in module.Descriptor.Requires)
            {
                if (!providers.TryGetValue(capability, out var provider))
                    throw new InvalidOperationException($"Module '{id}' requires missing '{capability}'.");
                Visit(provider);
            }

            visiting.Remove(id);
            ordered.Add(id);
            result.Add(module);
        }
    }

}

internal static class DescriptorValidator
{
    public static void Validate(ModuleDescriptor descriptor)
    {
        if (!IsName(descriptor.Id))
            throw new InvalidOperationException("Invalid module ID.");
        if (descriptor.Version?.Split('.') is not { Length: 3 } parts ||
            parts.Any(p => p.Length == 0 || (p.Length > 1 && p[0] == '0') || !p.All(char.IsAsciiDigit)))
            throw new InvalidOperationException($"Invalid version for '{descriptor.Id}'.");

        ValidateNames(descriptor.DependsOn, nameof(descriptor.DependsOn));
        ValidateNames(descriptor.Requires, nameof(descriptor.Requires));
        ValidateNames(descriptor.Provides, nameof(descriptor.Provides));

        void ValidateNames(string[] names, string field)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (names is null || names.Any(name => !IsName(name) || !seen.Add(name)))
                throw new InvalidOperationException($"Invalid {field} for '{descriptor.Id}'.");
        }
    }

    private static bool IsName(string name) =>
        !string.IsNullOrEmpty(name) && !name.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));
}
