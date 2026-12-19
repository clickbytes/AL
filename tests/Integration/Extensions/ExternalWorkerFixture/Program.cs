using AL.Extensions;

const string id = "fixture.worker";
const int major = 1, minor = 0;
if (args is ["--budget-child"]) return 0;
if (args is ["--al-terminal-session", "fixture.terminal"]) return TerminalProviderFixture.Run();
var wrongVersionArgument = args is ["--bad-version"];
if (args.Length != 0 && !wrongVersionArgument) return 2;
#if INCOMPATIBLE_FIXTURE
var incompatibleBuild = true;
#else
var incompatibleBuild = false;
#endif
using var input = Console.OpenStandardInput();
using var output = Console.OpenStandardOutput();
try
{
    var handshake = (await ExtensionProtocol.ReadAsync(input)).Message;
    if (handshake is not { Kind: ExtensionMessageKind.Hello, Id: id, Major: major, Minor: minor }) return 3;
#if DELAYED_FIXTURE
    await Task.Delay(TimeSpan.FromMilliseconds(1200));
#endif
    await ExtensionProtocol.WriteAsync(output,
        handshake with { Kind = ExtensionMessageKind.HelloAck, Major = incompatibleBuild || wrongVersionArgument ? major + 1 : major });
    if (incompatibleBuild) await Task.Delay(Timeout.InfiniteTimeSpan);
    if (wrongVersionArgument) return 0;

    while (true)
    {
        var request = await ExtensionProtocol.ReadAsync(input);
        var message = request.Message;
        if (message.Id != id || message.Major != major || message.Minor != minor ||
            message.Generation != handshake.Generation) return 3;
        if (message.Kind == ExtensionMessageKind.Drain)
        {
            await ExtensionProtocol.WriteAsync(output, message with { Kind = ExtensionMessageKind.Drained });
            return 0;
        }
        if (message.Kind != ExtensionMessageKind.Invoke) return 3;
        var response = message with { Kind = ExtensionMessageKind.Result, BinaryLength = 0 };
        switch (message.Operation)
        {
            case "fixture.echo@1" when request.Binary.Length <= 1024:
                await ExtensionProtocol.WriteAsync(output, response, request.Binary);
                break;
            case "fixture.status@1" when request.Binary.Length == 0:
                await ExtensionProtocol.WriteAsync(output, response, "ready"u8.ToArray());
                break;
            case "fixture.budget@1" when request.Binary.Length == 0:
                await ExtensionProtocol.WriteAsync(output, response, FixtureBudget.Run());
                break;
            case "fixture.crash@1" when request.Binary.Length == 0:
                return 23;
            case "fixture.pause-read@1" when request.Binary.Length == 0:
                await ExtensionProtocol.WriteAsync(output, response, "paused"u8.ToArray());
                await Task.Delay(Timeout.InfiniteTimeSpan);
                return 24;
            case "fixture.stall@1" when request.Binary.Length == 0:
                await Task.Delay(Timeout.InfiniteTimeSpan);
                return 24;
            default:
                await ExtensionProtocol.WriteAsync(output, response with { Error = "fixture_invalid_request" });
                break;
        }
    }
}
catch (Exception failure) when (failure is IOException or InvalidDataException)
{
    return 4;
}
