using AL.Session.Client;
using AL.SessionProbe;

if (args.Length != 1 || !Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out Guid id)
    || id == Guid.Empty)
    return 2;

using var timeout = new CancellationTokenSource(args[0] switch
{
    "hold-seven" => TimeSpan.FromMinutes(75),
    "measure" => TimeSpan.FromMinutes(10),
    _ => TimeSpan.FromSeconds(90)
});
var ct = timeout.Token;
// Before the first client, which may start the host.
var profile = ProbeProfile.Enter();
int code = await RunAsync();
profile.Leave(passed: code == 0);
return code;

async Task<int> RunAsync()
{
    try
    {
        switch (args[0])
        {
            case "listing":
                await ListingMeasurements.RunAsync(ct);
                return 0;
            case "extensions-default":
                await DefaultExtensionChecks.RunAsync(ct);
                return 0;
            case "measure":
                await ControlMeasurements.RunAsync(ct);
                return 0;
            case "hold-seven":
                await ControlMeasurements.HoldAsync(ct);
                return 0;
            case "empty":
                await using (var client = await SessionClient.OpenAsync(ct))
                {
                    var sessions = await client.ListAsync(ct);
                    Console.WriteLine($"{{\"Generation\":\"{client.Generation}\",\"Count\":{sessions.Length}," +
                        $"\"Pid\":{client.OwnerProcessId},\"Birth\":{client.OwnerStartedUtcTicks}}}");
                    return sessions.Length == 0 ? 0 : 1;
                }
            case "channels":
                await ChannelChecks.RunAsync(ct);
                break;
            case "terminal":
                await TerminalChecks.RunAsync(ct);
                break;
            case "ssh-loopback":
                await SshLoopbackChecks.RunAsync(ct);
                break;
            case "ownership":
                await OwnershipChecks.RunAsync(ct);
                break;
            case "continuity":
                await ContinuityChecks.RunAsync(ct);
                break;
            default: return 2;
        }
        return 0;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error.GetType().Name);
        if (error is InvalidOperationException && error.Message.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            Console.Error.WriteLine(error.Message);
        return 1;
    }
}
