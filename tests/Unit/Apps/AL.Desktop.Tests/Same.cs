/// <summary>The comparison of the checks that were statements of the program.</summary>
internal static class Same
{
    internal static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}, received {actual}.");
    }
}
