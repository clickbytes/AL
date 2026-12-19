using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace AL.Session.Transport;

public sealed class Installation
{
    public const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    internal const string Host = "AL.SessionHost.exe";
    private readonly string directory = AppContext.BaseDirectory;
    private readonly PeerAuthenticator authenticator;
    private readonly ImagePins pins;
    public string Name { get; }
    public string Control => Name + "-control";
    public string Data => Name + "-data";

    public Installation()
    {
        using var self = Process.GetCurrentProcess();
        using var identity = WindowsIdentity.GetCurrent();
        int session = self.SessionId;
        string? value = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        Guid instance = string.IsNullOrEmpty(value) ? Guid.Empty : Guid.Parse(value);
        string root = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory.ToUpperInvariant())));
        Name = $"AL-R02-{identity.User!.Value}-{session}-{root[..24]}-{instance:N}";
        pins = new ImagePins(directory);
        authenticator = new PeerAuthenticator(session, directory, pins);
    }

    public Process Authenticate(PipeStream pipe) => authenticator.Authenticate(pipe);

    public string VerifiedHostPath()
    {
        pins.Verify(Host);
        return Path.Combine(directory, Host);
    }
}
