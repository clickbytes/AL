namespace AL.Session.Client;

public sealed class SessionLaneClosedException() : InvalidOperationException("The session channel is closed.");

/// <summary>An exchange with the session host broke off, so its outcome is unknown and the channel is closed.</summary>
public sealed class SessionConnectionException(string message, Exception cause) : IOException(message, cause);

public sealed class SessionProtocolException(string code) : InvalidOperationException(code)
{
    public string Code { get; } = code;
}
