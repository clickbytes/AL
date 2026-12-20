namespace AL.Session.Client;

public sealed class SessionLaneClosedException() : InvalidOperationException("The session channel is closed.");

public sealed class SessionProtocolException(string code) : InvalidOperationException(code)
{
    public string Code { get; } = code;
}
