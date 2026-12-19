using AL.Runtime.Modules;
using System.Text.Json;
using Modules;

namespace AL.Runtime.ConsoleApi;

internal static class Command
{
    internal static async Task<string> Execute(string[] args, CancellationToken token)
    {
        if (args is not (["status"] or ["measure"])) throw new ModuleError("usage");
        var query = args[0] == "measure" ? await Input.ReadAsync(token) : null;
        if (query != null) GridModule.Validate(query);
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(token);
        var json = ResponseJson.Default;
        if (query == null)
        {
            var status = new RuntimeStatus(1, JsonSerializer.IsReflectionEnabledByDefault,
                RuntimeFactory.Capacity, host.Status());
            return JsonSerializer.Serialize(status, json.RuntimeStatus);
        }
        await using var client = RuntimeFactory.Bind(host);
        int cells = await client.SendAsync(query, token);
        int displayed = host.Get<DisplayModule>(RuntimeFactory.Display).Last;
        return JsonSerializer.Serialize(new Measured(cells, displayed), json.Measured);
    }
}
