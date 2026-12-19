namespace AL.Composition.Tests;

internal static class Check
{
    public static void That(bool value, string reason)
    {
        if (!value) throw new Exception(reason);
    }

    public static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new Exception("Expected exception was not thrown.");
    }

    public static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T error) { return error; }
        throw new Exception("Expected exception was not thrown.");
    }
}
