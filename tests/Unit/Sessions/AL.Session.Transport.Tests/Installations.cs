using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using AL.Session.Transport;

/// <summary>Temporary installation folders with copies of this program under the names of the product.</summary>
internal sealed class Installations : IDisposable
{
    internal const string Desktop = "AL.Desktop.exe";
    internal const string Host = Installation.Host;
    private static readonly string Program = Environment.ProcessPath!;
    private bool passed;

    internal string Root { get; } = Directory.CreateTempSubdirectory("al-transport-").FullName;

    internal static int Session { get; } = CurrentSession();

    /// <summary>Copies the build folder of this program and names one more copy of it.</summary>
    internal string Add(string folder, params string[] names)
    {
        string directory = Directory.CreateDirectory(Path.Combine(Root, folder)).FullName;
        foreach (string file in Directory.GetFiles(AppContext.BaseDirectory))
            File.Copy(file, Path.Combine(directory, Path.GetFileName(file)), overwrite: true);
        foreach (string name in names) File.Copy(Program, Path.Combine(directory, name), overwrite: true);
        return directory;
    }

    internal static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static void Pin(string directory, params string[] names) =>
        File.WriteAllLines(Path.Combine(directory, "session.images"),
            names.Select(name => $"{Hash(Path.Combine(directory, name))} {name}"));

    internal static PeerAuthenticator Authenticator(string directory, int? session = null) =>
        new(session ?? Session, directory, new ImagePins(directory));

    /// <summary>Connects a copy to this process and tells what the authenticator says about it.</summary>
    /// <param name="hostSide">True: the copy listens, and this process is the client that checks it.</param>
    internal static async Task<string> AdmitAsync(string executable, bool hostSide, PeerAuthenticator authenticator,
        Action<PeerProcess>? connected = null)
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        string name = "AL-test-" + Guid.NewGuid().ToString("N");
        using PipeStream pipe = hostSide
            ? new NamedPipeClientStream(".", name, PipeDirection.InOut, Installation.Options)
            : new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, Installation.Options);
        var accept = (pipe as NamedPipeServerStream)?.WaitForConnectionAsync(limit.Token);
        using var peer = await PeerProcess.StartAsync(executable, hostSide ? "listen" : "connect", name, limit.Token);
        if (pipe is NamedPipeClientStream client) await client.ConnectAsync(limit.Token);
        else await accept!;
        connected?.Invoke(peer);
        try
        {
            using Process accepted = authenticator.Authenticate(pipe);
            return "accepted";
        }
        catch (Exception refusal) when (refusal is UnauthorizedAccessException or IOException or InvalidDataException)
        {
            return $"{refusal.GetType().Name} {refusal.Message}";
        }
    }

    internal const string Unknown = "UnauthorizedAccessException unknown_peer";

    internal static void Require(string expected, string actual, string message)
    {
        if (actual != expected) throw new InvalidOperationException($"{message}: expected {expected}, got {actual}");
    }

    internal void Passed() => passed = true;

    public void Dispose()
    {
        if (!passed)
        {
            Console.Error.WriteLine($"The folders of the failed check are kept: {Root}");
            return;
        }
        // The system can hold the image of an ended process for a moment.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                return;
            }
            catch (Exception ex) when (attempt < CheckLimits.Hang.TotalSeconds * 20 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }
    }

    private static int CurrentSession()
    {
        using var self = Process.GetCurrentProcess();
        return self.SessionId;
    }
}
