using AL.Session.Client;

if (args is not ["create" or "resume"] ||
    !Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) ||
    instance == Guid.Empty || !File.Exists(Path.Combine(AppContext.BaseDirectory, "quiet.enabled")))
    return 2;

using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
var ct = limit.Token;
await using var client = await SessionClient.OpenAsync(ct);
var list = await client.ListAsync(ct);
bool opening = args[0] == "create";
if (opening ? list.Length != 0 : list.Length != 1) return 3;
var session = opening ? await client.CreateAsync("cmd", 87, 25, ct) : await client.AttachAsync(list[0].Id, ct);
if (!opening)
{
    if (session.CanWrite) return 4;
    session = await client.TakeAsync(session.Id, session.Epoch, ct);
}
var before = (await client.ReadAsync(session.Id, -1, ct)).Frame!;
string id = opening ? "ONE" : "TWO";
await client.WriteAsync(session.Id, session.Epoch, $"echo AL^_QUIET_{id}\r", ct);
while (true)
{
    var frame = (await client.ReadAsync(session.Id, -1, ct)).Frame!;
    if (frame.Runs.Any(run => run.Text.Contains("AL_QUIET_" + id, StringComparison.Ordinal))) break;
    await Task.Delay(50, ct);
}
await Task.Delay(400, ct);
var after = (await client.ReadAsync(session.Id, -1, ct)).Frame!;
if (opening) await client.DetachAsync(session.Id, ct);
else await client.CloseAsync(session.Id, session.Epoch, ct);
Console.WriteLine($"{client.Generation} {client.OwnerProcessId} {client.OwnerStartedUtcTicks} " +
    $"{session.Id} {session.ProcessId} {session.StartedUtcTicks} {session.Epoch} {before.Offset} {after.Offset}");
return 0;
