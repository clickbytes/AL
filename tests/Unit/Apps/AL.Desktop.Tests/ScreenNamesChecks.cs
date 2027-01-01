using AL.Desktop;

/// <summary>What a screen is called before and after the person names it.</summary>
internal static class ScreenNamesChecks
{
    internal static void Run()
    {
        var names = new ScreenNames();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        Check(names.Title(first, 0) == "Screen 1" && names.Title(second, 1) == "Screen 2" && names.Find(first) is null,
            "a screen without a name is called by its place");
        names.Set(first, "Build");
        Check(names.Title(first, 3) == "Build" && names.Find(first) == "Build", "the given name stays in every place");
        Check(names.Given.Count == 1 && names.Given[first] == "Build", "only given names are saved");
        names.Set(first, "Tests");
        Check(names.Title(first, 0) == "Tests", "a new name replaces the old one");
        names.Remove(first);
        Check(names.Title(first, 0) == "Screen 1" && names.Given.Count == 0, "a removed screen has no name");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Screen names: " + what);
    }
}
