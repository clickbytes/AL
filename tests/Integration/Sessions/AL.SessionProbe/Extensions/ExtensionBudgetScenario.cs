using System.Globalization;
using System.Text;
using AL.Session.Client;
using AL.Session.Contracts;
using static AL.SessionProbe.ExtensionSteps;

namespace AL.SessionProbe;

internal static class ExtensionBudgetScenario
{
    internal static async Task<string> CheckPlacementBudgetsAsync(SessionClient scopedClient, SessionInfo scopedSession,
        Guid scopedGeneration, SessionClient sharedClient, Guid sharedGeneration, CancellationToken token)
    {
        const string operation = "fixture.budget";
        var reports = await Task.WhenAll(
            scopedClient.InvokeSessionExtensionAsync(scopedSession.Id, scopedSession.Epoch, scopedGeneration,
                operation, [], token),
            sharedClient.InvokeExtensionAsync(sharedGeneration, operation, [], token));
        var scoped = Check(reports[0], scopedGeneration);
        var shared = Check(reports[1], sharedGeneration);
        var overlap = Math.Min(scoped.End, shared.End) - Math.Max(scoped.Start, shared.Start);
        Require(overlap >= 300, "both workers ran CPU work during the same interval");
        return $"session_job=[{scoped.Report}] shared_job=[{shared.Report}] job_overlap_ms={overlap}";

        static (string Report, long Start, long End) Check(ExtensionControlResult reply, Guid generation)
        {
            Require(reply.Generation == generation && reply.Payload is { Length: > 0 and <= 256 },
                "budget reply identity");
            var report = Encoding.UTF8.GetString(reply.Payload!);
            var fields = report.Split(' ').Select(field => field.Split('=', 2)).ToDictionary(
                field => field[0], field => long.Parse(field[1], NumberStyles.None, CultureInfo.InvariantCulture));
            Require(fields["cpu"] == 200 && fields["memory"] == 64L * 1024 * 1024 &&
                fields["processes"] == 1 && fields["active"] == 1 && fields["listed"] == 1 && fields["own_pid"] == 1 &&
                fields["cpu_ticks"] > 0 && fields["peak"] is > 4L * 1024 * 1024 and <= 64L * 1024 * 1024 &&
                fields["mem_denied"] == 1 && fields["child_denied"] == 1, $"worker job enforcement: {report}");
            return (report, fields["load_from"], fields["load_to"]);
        }
    }
}
