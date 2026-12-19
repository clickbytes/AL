using System.Text;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

internal static class RecoveryFolderChecks
{
    internal static async Task RunAsync()
    {
        var generation = Guid.NewGuid();
        var client = Guid.NewGuid();
        var provider = new FakeProvider();
        var sessions = new SessionDirectory(provider);
        var create = new Request("create", Guid.NewGuid(), generation, client, Text: "fake", Columns: 80, Rows: 24);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Task<Reply> Send(Request request) => sessions.HandleAsync(request,
            new Reply(request.RequestId, generation, request.Client), false, limit.Token);

        using (var wire = new MemoryStream())
        {
            await Wire.SendAsync(wire, create, limit.Token);
            Check(!Encoding.UTF8.GetString(wire.ToArray()).Contains("WorkingDirectory", StringComparison.Ordinal),
                "default creation request preserves its wire fields");
        }

        var temp = Directory.CreateTempSubdirectory("AL recovery & folder ");
        try
        {
            var folder = temp.FullName;
            var request = create with { Op = "create.folder", Domain = "background", WorkingDirectory = folder };
            Check((await Send(create with { WorkingDirectory = folder })).Error == "unexpected_working_directory",
                "ordinary creation rejects the working folder field");
            Check((await Send(request with { Domain = "unknown" })).Error == "invalid_domain",
                "folder creation rejects an unknown domain");
            Check((await Send(request with { Text = "command /c dir" })).Error == "unsupported_shell",
                "folder creation only uses an approved shell");
            foreach (var invalid in new[] { null, "relative", @"C:drive-relative", @"\root-relative", @"\\server\share", @"\\?\C:\",
                @"\\.\C:\", folder + "\0", folder + @"\..", folder + @"\missing" })
                Check((await Send(request with { WorkingDirectory = invalid })).Error == "invalid_working_directory",
                    "folder creation rejects an unsafe or unavailable working folder");
            Check(provider.Opened.Count == 0 && provider.WorkingDirectory is null, "invalid requests never reach the provider");

            using var stream = new MemoryStream();
            await Wire.SendAsync(stream, request, limit.Token);
            stream.Position = 0;
            var copy = await Wire.ReadRequestAsync(stream, limit.Token);
            Check(RecoveryFolder.IsAvailable(folder) && copy.WorkingDirectory == folder,
                "working folder survives wire encoding and can contain literal spaces and ampersands");
            var created = (await Send(copy)).Info ?? throw new InvalidOperationException("Approved shell did not start");
            Check(created is { CanWrite: true, Shell: "fake" } && provider.WorkingDirectory == folder && provider.Opened.Count == 1,
                "provider receives the exact approved folder and preserves writer assignment");
            var domains = (await Send(new Request("domains", Guid.NewGuid(), generation, client))).Domains!;
            Check(domains.Single(domain => domain.Id == "background").ReservedSlots == 1,
                "folder creation uses the requested resource domain");
            var observer = await Send(new Request("attach", Guid.NewGuid(), generation, Guid.NewGuid(), Session: created.Id));
            Check(observer.Info is { CanWrite: false }, "an attachment to a folder-created shell remains an observer");
        }
        finally
        {
            await sessions.ReapAsync(all: true);
            temp.Delete();
        }
        Console.WriteLine("PASS approved working folder wire shape, validation, shell allowlist, domain and writer lease");
    }

    private static void Check(bool success, string checkpoint)
    {
        if (!success) throw new InvalidOperationException(checkpoint);
    }
}
