namespace AL.Desktop;

/// <summary>The projects whose evidence the person allowed to share, for every window. Saving the project or model
/// settings and closing AL end it.</summary>
internal sealed class SharingConsent
{
    private readonly HashSet<Guid> allowed = [];

    internal bool Covers(IEnumerable<Guid> projects) => projects.All(allowed.Contains);
    internal void Grant(IEnumerable<Guid> projects) => allowed.UnionWith(projects);
    internal void Expire() => allowed.Clear();
}
