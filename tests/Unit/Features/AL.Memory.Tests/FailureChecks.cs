using AL.Memory;

internal static class FailureChecks
{
    internal static async Task RunAsync(ActivityStore db, Guid first, Guid second, DateTimeOffset now)
    {
        var before = now.AddHours(-2);
        var stop = CancellationToken.None;
        var retry = new ActivityItem("ci-1", first, before, "ci", "Failed build", Worktree: "main",
            Operation: "ci/tree/full", State: "failed");
        await db.AppendAsync([
            retry,
            retry with { Key="ci-2", Worktree="feature" },
            retry with { Key="ci-3", ProjectId=second },
            retry with { Key="ci-4", State="passed", Title="Retry succeeded", Occurred=before.AddMinutes(2) },
            retry with { Key="ci-5", Occurred=before.AddMinutes(1) },
            retry with { Key="ci-6", Worktree="feature", State="passed", Occurred=now },
        ], stop);
        var failures = await db.FailuresAsync([first, second], before, before.AddMinutes(15), stop);
        if (!failures.Select(row => row.Key).ToHashSet().SetEquals(["ci-2", "ci-3"]))
            throw new Exception("A retry cleared an unrelated project or worktree.");
        var open = await db.FailuresAsync([first], before, now.AddSeconds(1), stop);
        if (open.Any(entry => entry.Operation == retry.Operation))
            throw new Exception("A resolved failure remained active.");
    }
}
