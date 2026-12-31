using AL.Memory;

internal static class SearchChecks
{
    internal static async Task RunAsync(ActivityStore db, ActivityQuery query, Guid project, DateTimeOffset now)
    {
        var token = CancellationToken.None;
        var range = query with { Search = "deposit" };
        if ((await db.QueryAsync(range, token)).Items.Count != 0) throw new Exception("Unexpected original match");
        await db.AppendAsync([
            new("earlier", project, now.AddMinutes(-9), "status", "Deposit"),
            new("later", project, now.AddMinutes(2), "status", "Deposit")], token);
        if ((await db.QueryAsync(range, token)).Items.Single().Key != "earlier")
            throw new Exception("An out-of-order arrival was skipped while extending the index.");
        var moved = range with { From = range.From.AddMinutes(3), To = now.AddMinutes(3) };
        if ((await db.QueryAsync(moved, token)).Items.Count != 2)
            throw new Exception("The moving time window missed a new result.");
        if ((await db.QueryAsync(moved with { Projects = [project] }, token)).Items.Count != 2)
            throw new Exception("Scope restriction invalidated an authorized row.");
        await db.DeleteAsync(project, "earlier", token);
        if ((await db.QueryAsync(moved, token)).Items.Single().Key != "later")
            throw new Exception("A deleted event was still indexed.");
    }
}
