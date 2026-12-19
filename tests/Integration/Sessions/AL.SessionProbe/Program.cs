using AL.Session.Client;
using AL.SessionProbe;

if (args.Length != 1 || !Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out Guid id)
    || id == Guid.Empty)
    return 2;

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
var ct = timeout.Token;
try
{
    switch (args[0])
    {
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
        case "ownership":
            await OwnershipChecks.RunAsync(ct);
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
