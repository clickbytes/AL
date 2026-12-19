using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.PtyProbe;

internal static class Containment
{
    internal static int Run(string pwsh)
    {
        var started = DateTime.UtcNow;
        Trial negative, positive;
        using (var script = new ControlledScript())
        {
            // Same executable, arguments and marker. Denial runs first in an empty directory.
            negative = Measure(script, pwsh, deny: true);
            positive = Measure(script, pwsh, deny: false);
        }
        bool passed = negative.Status == "PASS" && positive.Status == "PASS" &&
                      negative.CommandSha256 == positive.CommandSha256;
        var probe = typeof(Containment).Assembly.Location;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            status = passed ? "PASS" : "FAIL",
            started,
            probeSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(probe))),
            os = Environment.OSVersion.VersionString,
            runtime = RuntimeInformation.FrameworkDescription,
            architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            pwsh = FileVersionInfo.GetVersionInfo(pwsh).ProductVersion,
            negative,
            positive
        }, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        return passed ? 0 : 1;
    }

    private static Trial Measure(ControlledScript script, string pwsh, bool deny)
    {
        var clock = Stopwatch.StartNew();
        var result = new Trial(script.CommandHash(pwsh));
        try
        {
            Exercise(script, pwsh, deny, result);
            result.Status = "PASS";
        }
        catch (Exception error)
        {
            result.Failure = error.Message;
        }
        result.ElapsedMs = clock.ElapsedMilliseconds;
        return result;
    }

    private static void Exercise(ControlledScript script, string pwsh, bool deny, Trial r)
    {
        const int AccessDenied = 5;
        const uint TreeStopped = 79, StartDenied = 80;
        using var console = new ConPty(90, 24);
        using var job = new JobObject(maxProcesses: 2);
        Require(!script.Entered(), "Pre-existing marker");
        using var root = console.LaunchSuspended(pwsh, script.Args);
        r.RootPid = root.Pid;
        r.RootCreatedFileTime = root.Lease.CreatedFileTime;
        (r.AssignmentSucceeded, r.AssignmentError) = job.Assign(root.Lease, queryOnly: deny);
        r.RootMemberBeforeResume = job.Contains(root.Lease);
        r.ActiveBeforeResume = job.Active();
        r.MarkerBeforeResume = script.Entered();
        Require(!root.Lease.Exited(0) && r.MarkerBeforeResume == false, "Invalid suspended state");

        if (deny || r.AssignmentSucceeded != true)
        {
            r.RootExitCode = root.Stop(StartDenied);
            r.ActiveAfter = job.WaitForEmpty();
            r.MarkerCreated = script.Entered();
            Require(deny && r.AssignmentSucceeded == false && r.AssignmentError == AccessDenied,
                "Unexpected AssignProcessToJobObject result");
            Require(r.RootMemberBeforeResume == false && r.ActiveBeforeResume == 0 &&
                    !r.Resumed && r.MarkerCreated == false && r.ActiveAfter == 0 &&
                    r.RootExitCode == StartDenied, "Denial did not stop the suspended process safely");
            return;
        }

        Require(r.RootMemberBeforeResume == true && r.ActiveBeforeResume == 1, "Root not in job");
        r.PreviousSuspendCount = root.Resume();
        r.Resumed = r.PreviousSuspendCount == 1;
        Require(r.Resumed, "Unexpected primary thread suspend count");

        var reported = ControlledScript.ReadChild(console.Output);
        using var child = ProcessLease.Observe(reported.Pid);
        r.ChildPid = child.Pid;
        r.ChildCreatedFileTime = child.CreatedFileTime;
        r.ChildReportedFileTime = reported.Created;
        r.ChildMember = job.Contains(child);
        r.ActiveWithChild = job.Active();
        r.MarkerCreated = script.Entered();
        Require(r.MarkerCreated == true, "Positive control missing marker");
        Require(r.ChildCreatedFileTime == reported.Created && child.Pid != root.Pid &&
                r.ChildMember == true && r.ActiveWithChild == 2 && !child.Exited(0) &&
                !root.Lease.Exited(0), "Unexpected tree or identity");

        var offset = console.Output.Length;
        console.Send("g");
        console.Output.Expect("AL-WORK-1", offset);
        r.WorkAcknowledged = true;
        job.Stop(TreeStopped);
        r.RootExitCode = root.WaitForExit();
        r.ChildExitCode = child.WaitForExit();
        r.ActiveAfter = job.WaitForEmpty();
        Require(r.RootExitCode == TreeStopped && r.ChildExitCode == TreeStopped &&
                r.ActiveAfter == 0, "Tree cleanup did not complete");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}

internal sealed class Trial(string commandSha256)
{
    public string CommandSha256 { get; } = commandSha256;
    public string Status { get; set; } = "FAIL";
    public string? Failure { get; set; }
    public long ElapsedMs { get; set; }
    public uint? RootPid { get; set; }
    [JsonNumberHandling(JsonNumberHandling.WriteAsString)]
    public long? RootCreatedFileTime { get; set; }
    public bool? AssignmentSucceeded { get; set; }
    public int? AssignmentError { get; set; }
    public bool? RootMemberBeforeResume { get; set; }
    public uint? ActiveBeforeResume { get; set; }
    public bool? MarkerBeforeResume { get; set; }
    public uint? PreviousSuspendCount { get; set; }
    public bool Resumed { get; set; }
    public bool? MarkerCreated { get; set; }
    public uint? ChildPid { get; set; }
    [JsonNumberHandling(JsonNumberHandling.WriteAsString)]
    public long? ChildReportedFileTime { get; set; }
    [JsonNumberHandling(JsonNumberHandling.WriteAsString)]
    public long? ChildCreatedFileTime { get; set; }
    public bool? ChildMember { get; set; }
    public bool? WorkAcknowledged { get; set; }
    public uint? ActiveWithChild { get; set; }
    public uint? RootExitCode { get; set; }
    public uint? ChildExitCode { get; set; }
    public uint? ActiveAfter { get; set; }
}
