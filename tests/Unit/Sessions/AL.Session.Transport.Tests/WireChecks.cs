using AL.Session.Contracts;
using AL.Session.Transport;

internal static class WireChecks
{
    internal static async Task RunAsync()
    {
        using var pipe = new MemoryStream();
        var request = new Request("list", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Sequence: 3);
        await Wire.SendAsync(pipe, request, CancellationToken.None);
        pipe.Position = 0;
        if (await Wire.ReadRequestAsync(pipe, CancellationToken.None) != request)
            throw new InvalidOperationException("a request changed on the way");
        Console.WriteLine("PASS a request arrives as it was sent");
    }
}
