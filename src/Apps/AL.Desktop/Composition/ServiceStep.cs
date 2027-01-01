namespace AL.Desktop;

/// <summary>
/// One service with a life of its own: what starts it and what ends it. Both run on the thread of the interface, and
/// the end is safe after a start that failed.
/// </summary>
/// <param name="Name">Without spaces: it names the module and the failure.</param>
internal sealed record ServiceStep(string Name, Func<Task> Start, Func<Task> End);
