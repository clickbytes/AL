using AL.Session.Contracts;
using AL.Session.Transport;
using static AL.SessionHost.Tests.DirectoryFixture;

namespace AL.SessionHost.Tests;

internal static class WireShapeChecks
{
    internal static async Task RunAsync()
    {
        using var fixture = new DirectoryFixture();
        var (a, ct) = (fixture.A, fixture.Token);
        Request New(string op, Guid client, Guid id = default, long epoch = 0) => fixture.New(op, client, id, epoch);

        var extensionStart = New("extensions.start", a) with
        {
            Extension = new(@"C:\fixture", new string('A', 64), new string('B', 64), [])
        };
        var extensionCall = New("extensions.call", a) with
        {
            Extension = new(Generation: Guid.NewGuid(), CapabilityId: "fixture.status", Payload: [])
        };
        var extensionStop = New("extensions.stop", a) with
        {
            Extension = new(Generation: Guid.NewGuid())
        };
        foreach (var extensionRequest in new[] { extensionStart, extensionCall, extensionStop })
        {
            using var stream = new MemoryStream();
            await Wire.SendAsync(stream, extensionRequest, ct);
            stream.Position = 0;
            var copy = await Wire.ReadRequestAsync(stream, ct);
            Check(CommandPolicy.Check(copy, data: false) is null);
        }
        Check(CommandPolicy.Check(extensionCall with { Extension = extensionCall.Extension! with { Payload = null } },
            data: false) == "invalid_extension_request");
        Console.WriteLine("PASS extension control wire shapes, including empty permissions and payload");
    }
}
