using AL.Commands;

internal static class DispatcherChecks
{
    internal static async Task RunAsync(CapabilityRegistry registry)
    {
        var target = new Target();
        var theme = registry.Find(CapabilityRegistry.Theme)!;
        var font = registry.Find(CapabilityRegistry.FontSize)!;
        var action = registry.Find(CapabilityRegistry.SplitView)!;

        Equal("terminal.style.font.size = 17", await AlcDispatcher.ExecuteAsync(
            new(font, 16, AlcIntent.Write), target));
        Equal("validate,write-int,read-int", target.Drain());
        Equal("terminal.style.font.size = 17", await AlcDispatcher.ExecuteAsync(
            new(font, null, AlcIntent.Read), target));
        Equal("validate,read-int", target.Drain());
        Equal("terminal.style.theme = \"Midnight\"", await AlcDispatcher.ExecuteAsync(
            new(theme, "Midnight", AlcIntent.Write), target));
        Equal("validate,write-choice,read-choice", target.Drain());
        Equal("terminal.style.theme = \"Carbon\"", await AlcDispatcher.ExecuteAsync(
            new(theme, null, AlcIntent.Read), new Target()));
        Equal("split result", await AlcDispatcher.ExecuteAsync(new(action, null, AlcIntent.Invoke), target));
        Equal("validate,invoke", target.Drain());

        AlcPlan[] malformed =
        [
            new(font, 5, AlcIntent.Write), new(font, 73, AlcIntent.Write),
            new(font, "16", AlcIntent.Write), new(font, 16, AlcIntent.Read),
            new(font with { IsReadOnly = true }, 16, AlcIntent.Write),
            new(theme, "midnight", AlcIntent.Write), new(theme, null, AlcIntent.Invoke),
            new(action, null, AlcIntent.Read), new(action, "extra", AlcIntent.Invoke),
            new(action, null, (AlcIntent)100), new(null!, null, AlcIntent.Read),
        ];
        foreach (var plan in malformed)
            await RejectAsync<InvalidOperationException>(() => AlcDispatcher.ExecuteAsync(plan, target));
        Equal("", target.Drain());

        target.ValidateRequest = () => throw new UnauthorizedAccessException("denied");
        await RejectAsync<UnauthorizedAccessException>(() =>
            AlcDispatcher.ExecuteAsync(new(font, 16, AlcIntent.Write), target));
        Equal("validate", target.Drain());

        using var resourceCancellation = new CancellationTokenSource();
        var resources = new ResourceTarget();
        var cpu = registry.Find(CapabilityRegistry.CpuLimit)!;
        var pending = AlcDispatcher.ExecuteAsync(new(cpu, 100, AlcIntent.Write), resources, resourceCancellation.Token);
        if (pending.IsCompleted || resources.Request != (CapabilityRegistry.CpuLimit, 100, resourceCancellation.Token))
            throw new InvalidOperationException("Expected pending async CPU limit mutation.");
        resources.Effective.SetResult(105);
        Equal("terminal.resources.cpu.limit = 105", await pending);
        Equal("validate", resources.Drain());

        // 0 reaches the window, which removes the limit and answers with 0.
        var removal = new ResourceTarget();
        var removing = AlcDispatcher.ExecuteAsync(new(cpu, 0, AlcIntent.Write), removal);
        if (removal.Request.Requested != 0)
            throw new InvalidOperationException("Expected a request to remove the limit.");
        removal.Effective.SetResult(0);
        Equal("terminal.resources.cpu.limit = 0", await removing);

        target.ValidateRequest = () => throw new InvalidOperationException("stale");
        await RejectAsync<InvalidOperationException>(() =>
            AlcDispatcher.ExecuteAsync(new(action, null, AlcIntent.Invoke), target));
        Equal("validate", target.Drain());

        target.ValidateRequest = null;
        target.FailWrite = true;
        await RejectAsync<InvalidOperationException>(() =>
            AlcDispatcher.ExecuteAsync(new(font, 16, AlcIntent.Write), target));
        Equal("validate,write-int", target.Drain());
        target.FailWrite = false;

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await RejectAsync<OperationCanceledException>(() =>
            AlcDispatcher.ExecuteAsync(new(font, 16, AlcIntent.Write), target, cancelled.Token));
        Equal("", target.Drain());

        using var revoked = new CancellationTokenSource();
        target.ValidateRequest = revoked.Cancel;
        await RejectAsync<OperationCanceledException>(() =>
            AlcDispatcher.ExecuteAsync(new(theme, "Midnight", AlcIntent.Write), target, revoked.Token));
        Equal("validate", target.Drain());
    }

    private static async Task RejectAsync<TError>(Func<Task> run) where TError : Exception
    {
        try { await run(); }
        catch (TError) { return; }
        throw new InvalidOperationException($"Expected {typeof(TError).Name}.");
    }

    private static void Equal(string expected, string actual)
    {
        if (expected != actual)
            throw new InvalidOperationException($"Expected '{expected}', received '{actual}'.");
    }

    private class Target : IAlcTarget
    {
        private readonly List<string> calls = [];
        private int size;
        private string theme = "Carbon";
        public Action? ValidateRequest { get; set; }
        public bool FailWrite { get; set; }

        public void Validate(Capability capability, AlcIntent intent)
        {
            calls.Add("validate");
            ValidateRequest?.Invoke();
        }

        public int ReadInteger(string id)
        {
            calls.Add("read-int");
            return size;
        }

        public void WriteInteger(string id, int value)
        {
            calls.Add("write-int");
            if (FailWrite) throw new InvalidOperationException("write failed");
            size = value + 1;
        }

        public string ReadChoice(string id)
        {
            calls.Add("read-choice");
            return theme;
        }

        public void WriteChoice(string id, string value)
        {
            calls.Add("write-choice");
            theme = value;
        }

        public Task<string> InvokeAsync(string id, CancellationToken cancellation)
        {
            calls.Add("invoke");
            return Task.FromResult("split result");
        }

        public string Drain()
        {
            var result = string.Join(",", calls);
            calls.Clear();
            return result;
        }
    }

    private sealed class ResourceTarget : Target, IAlcTarget
    {
        public (string Id, int? Requested, CancellationToken Token) Request { get; private set; }
        public TaskCompletionSource<int> Effective { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask<int> ApplyIntegerAsync(string id, int? value, CancellationToken cancellation)
        {
            Request = (id, value, cancellation);
            return new(Effective.Task);
        }
    }
}
