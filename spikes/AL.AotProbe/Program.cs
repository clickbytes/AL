using System.Text.Json;
using AL.AotProbe;
using Modules;

if (JsonSerializer.IsReflectionEnabledByDefault || ProbeJson.Default.GetTypeInfo(typeof(GridModule)) != null)
    return 3;

IHandler<CountCells, int> grid = new GridModule();
var display = new DisplayModule();
var mailbox = new EventMailbox(display);
try
{
    var request = JsonSerializer.Deserialize(Console.In.ReadToEnd(), ProbeJson.Default.CountCells)
        ?? throw new JsonException();
    int cells = await grid.HandleAsync(request, CancellationToken.None);

    // Keep the first event pending until the overflow decision has been made.
    if (!mailbox.TryPublish(new(cells)) || mailbox.TryPublish(new(-1)))
        return 4;
    await mailbox.DeliverAsync(CancellationToken.None);
    if (display.LastCellCount != cells || !mailbox.TryPublish(new(0)))
        return 5;
    await mailbox.DeliverAsync(CancellationToken.None);
    if (display.LastCellCount != 0)
        return 6;

    Console.WriteLine($"cells={cells} overflow=rejected reuse=ok reflection=off");
    return 0;
}
catch (JsonException)
{
    Console.Error.WriteLine("invalid_json");
    return 2;
}
catch (ModuleError error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
