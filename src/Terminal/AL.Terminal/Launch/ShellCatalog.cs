using AL.Session.Contracts;

namespace AL.Terminal;

/// <summary>Joins the shells that AL knows with their adapters. A new shell needs an entry and an adapter.</summary>
internal sealed class ShellCatalog(IShellLocations locations)
{
    private readonly Dictionary<string, IShellAdapter> adapters = new IShellAdapter[]
    {
        new PwshAdapter(locations), new WindowsPowerShellAdapter(locations), new CmdAdapter(locations),
        new GitBashAdapter(locations), new WslAdapter(locations)
    }.ToDictionary(adapter => adapter.Id, StringComparer.Ordinal);

    internal static ShellCatalog BuiltIn { get; } = new(new ComputerShellLocations());

    internal bool Supports(string requested)
    {
        var (id, userProfile) = KnownShells.Parse(requested);
        return KnownShells.Find(id) is { } shell && (!userProfile || shell.HasUserProfile);
    }

    /// <summary>The available shells in default preference order, then those that can also run a user profile.</summary>
    internal string[] Available()
    {
        var installed = KnownShells.BuiltIn.Where(shell => adapters[shell.Id].Locate() is not null).ToArray();
        return
        [
            .. installed.Select(shell => shell.Id),
            .. installed.Where(shell => shell.HasUserProfile).Select(shell => KnownShells.WithProfile(shell.Id))
        ];
    }

    internal (string Executable, string Arguments) Resolve(string requested)
    {
        if (!Supports(requested)) throw new ArgumentException("Unsupported shell", nameof(requested));
        var (id, userProfile) = KnownShells.Parse(requested);
        var adapter = adapters[id];
        var executable = adapter.Locate() ?? throw new FileNotFoundException("Shell unavailable");
        return (executable, adapter.Arguments(userProfile));
    }

    internal PromptIntegration? Prompts(string requested)
    {
        if (!Supports(requested)) return null;
        var (id, userProfile) = KnownShells.Parse(requested);
        return adapters[id].Prompts(userProfile);
    }
}
