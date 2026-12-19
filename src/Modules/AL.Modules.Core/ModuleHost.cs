namespace AL.Runtime.Composition;

internal sealed class ModuleHost : IAsyncDisposable
{
    private sealed record Entry(ModuleDescriptor Descriptor, IModuleLifetime Instance);

    private readonly Registration[] _plan;
    private readonly SemaphoreSlim _transition = new(1, 1);
    private bool _used;
    private volatile Entry[] _running = [];

    public ModuleHost(params Registration[] registrations) => _plan = ModuleGraph.Order(registrations);

    public async Task StartAsync(CancellationToken ct)
    {
        if (!_transition.Wait(0))
            throw new InvalidOperationException("Module host is changing state.");
        try
        {
            if (_used) throw new InvalidOperationException("Module host is single-use.");
            _used = true;
            _running = await ActivateAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _transition.Release();
        }
    }

    private async Task<Entry[]> ActivateAsync(CancellationToken ct)
    {
        var owned = new List<Entry>(_plan.Length);
        var instances = new HashSet<IModuleLifetime>(ReferenceEqualityComparer.Instance);
        ct.ThrowIfCancellationRequested();
        try
        {
            foreach (var registration in _plan)
            {
                var instance = registration.Create()
                    ?? throw new InvalidOperationException($"Null instance for '{registration.Descriptor.Id}'.");
                if (!instances.Add(instance))
                    throw new InvalidOperationException("Module instance already owned by this host.");
                owned.Add(new Entry(registration.Descriptor, instance));
                ct.ThrowIfCancellationRequested();
                await instance.StartAsync(ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
            }
            return owned.ToArray();
        }
        catch (Exception failure)
        {
            var errors = await StopAllAsync(owned).ConfigureAwait(false);
            if (errors.Count == 0) throw;
            errors.Insert(0, failure);
            throw new AggregateException(errors);
        }
    }

    public T Get<T>(string id) where T : class, IModuleLifetime
    {
        foreach (var entry in _running)
            if (entry.Descriptor.Id == id && entry.Instance is T module)
                return module;
        throw new InvalidOperationException($"No running module '{id}' of the requested type.");
    }

    public ModuleStatus[] Status() =>
        _running.Select(entry => new ModuleStatus(entry.Descriptor.Id, entry.Descriptor.Version, "running"))
                .ToArray();

    public async ValueTask DisposeAsync()
    {
        await _transition.WaitAsync().ConfigureAwait(false);
        try
        {
            _used = true;
            var owned = _running;
            _running = [];
            var errors = await StopAllAsync(owned).ConfigureAwait(false);
            if (errors.Count != 0) throw new AggregateException(errors);
        }
        finally
        {
            _transition.Release();
        }
    }

    private static async Task<List<Exception>> StopAllAsync(IReadOnlyList<Entry> entries)
    {
        var errors = new List<Exception>();
        for (var i = entries.Count - 1; i >= 0; --i)
        {
            try
            {
                await entries[i].Instance.StopAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }
        return errors;
    }
}
