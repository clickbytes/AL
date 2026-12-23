namespace AL.Agents;

internal static class ConversationId
{
    // The value becomes a process argument, so only the canonical UUID form is accepted.
    internal static string Require(string value) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty && value.Length == 36
            ? value : throw new ArgumentException("Enter a conversation UUID.", nameof(value));
}
