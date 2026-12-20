#if VARIANT_B || VARIANT_C
using System.Diagnostics.CodeAnalysis;
using AL.Session.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Modules;
#if VARIANT_C
using Microsoft.Extensions.Hosting;
using Modules.Hosting;
#endif

namespace HostingSpike;

internal static class Bootstrap
{
    private sealed class Owner(Fixture state) : IAppModule
    {
        // The platform passes these implementations to DI as Type. Preserve our own
        // constructors so this probe does not fail solely because of local trimming.
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(Handlers))]
        public void Register(IModuleBuilder builder)
        {
            builder.WithIdentity("owner", "1.0.0");
            builder.Services.AddSingleton(state);
            builder.Messages.Handle<ListSessions, SessionInfo[], Handlers>()
                .Handle<ClaimSession, SessionInfo, Handlers>().Publish<ChangeNotice>();
        }
    }

    private sealed class Client(Fixture state) : IAppModule
    {
#if VARIANT_C
        internal TaskCompletionSource<Entry> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal sealed class Entry(Client parent, Gateway gateway, IAvailability availability) : IHostedService
        {
            public Gateway Gateway => gateway;
            public bool Ready => availability.Ready;
            public bool Stopped { get; private set; }

            public Task StartAsync(CancellationToken ct)
            {
                parent.Started.SetResult(this);
                return Task.CompletedTask;
            }

            public Task StopAsync(CancellationToken ct)
            {
                Stopped = true;
                return Task.CompletedTask;
            }
        }
#endif
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(Observer))]
        public void Register(IModuleBuilder builder)
        {
            builder.WithIdentity("client", "1.0.0");
            builder.Services.AddSingleton(state);
            builder.Services.AddSingleton<Gateway>();
            builder.Messages.Require<ListSessions>().Require<ClaimSession>().Subscribe<ChangeNotice, Observer>();
#if VARIANT_C
            builder.Services.AddSingleton<IHostedService>(sp =>
                new Entry(this, sp.GetRequiredService<Gateway>(), sp.GetRequiredService<IAvailability>()));
#endif
        }
    }

#if VARIANT_B
    internal static async Task RunAsync(Fixture state, Func<Gateway, CancellationToken, Task> execute, CancellationToken ct)
    {
        // Dispatch converts non-module failures to "internal_error". Capture the
        // underlying managed exception in strict mode without changing the platform.
        if (!System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault)
            AppDomain.CurrentDomain.FirstChanceException += (_, error) =>
            {
                if (error.Exception is InvalidOperationException ex) Console.Error.WriteLine(ex);
            };
        using var app = new Runtime.Composition(new Owner(state), new Client(state));
        app.Build(new() { ["owner"] = "1.0.0", ["client"] = "1.0.0" });
        var gateway = app.Extensions<Gateway>().Single();
        app.Ready = () => true;
        try { await execute(gateway, ct); }
        finally { app.Ready = () => false; }
    }
#else
    internal static async Task RunAsync(Fixture state, Func<Gateway, CancellationToken, Task> execute, CancellationToken ct)
    {
        var builder = ModuleApp.CreateBuilder(["--urls=http://127.0.0.1:0"]).UseManifest("release.json");
        var client = new Client(state);
        builder.Modules.Add(new Owner(state)).Add(client);
        await using var app = builder.Build();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = app.RunAsync(stop.Token);
        try
        {
            if (await Task.WhenAny(run, client.Started.Task).WaitAsync(ct) == run)
            {
                await run;
                throw new InvalidOperationException("host exited before startup");
            }
            var entry = await client.Started.Task;
            while (!entry.Ready) await Task.Delay(1, ct);
            await execute(entry.Gateway, ct);
        }
        finally
        {
            stop.Cancel();
            await run.WaitAsync(ct);
        }
        if (!client.Started.Task.Result.Stopped) throw new InvalidOperationException("host did not stop");
    }
#endif
}
#endif
