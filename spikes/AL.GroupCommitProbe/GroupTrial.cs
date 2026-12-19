using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace AL.PtyProbe;

internal sealed record AliveProcess(uint Pid, string CreatedFileTime)
{
    internal static AliveProcess From(ProcessLease lease) => new(lease.Pid, lease.CreatedFileTime.ToString());
}

internal sealed class GroupTrial(string variant, bool control, string shell)
{
    private const uint limitMiB = 384;
    public string Variant => variant;
    public ParentSample? ParentBefore { get; private set; }
    public ParentSample? ParentAfter { get; private set; }
    public JobUsage? BeforeUsage { get; private set; }
    public JobUsage? AfterUsage { get; private set; }
    public DateTime Started { get; } = DateTime.UtcNow;
    public string Os => Environment.OSVersion.VersionString;
    public string Framework => RuntimeInformation.FrameworkDescription;
    public string? Pwsh => FileVersionInfo.GetVersionInfo(shell).ProductVersion;
    public string ProbeSha256 => Convert.ToHexString(SHA256.HashData(
        File.ReadAllBytes(typeof(GroupTrial).Assembly.Location)));
    public int PageBytes => Environment.SystemPageSize;
    public uint LogicalProcessors { get; } = Native.GetActiveProcessorCount(ushort.MaxValue);
    public ulong? AvailablePhysicalBytes { get; private set; }
    public bool Control => control;
    public uint LimitMiB => limitMiB;
    public int Maximum => control ? 24 : 48;
    public uint CompletionKey { get; private set; }
    public List<Packet> Packets { get; private set; } = [];
    public List<Observation> Points { get; } = [];
    public byte[]? Stream { get; private set; }
    public JobSettings? BeforeResume { get; private set; }
    public JobSettings? AfterWork { get; private set; }
    public bool? InheritedJob { get; private set; }
    public AliveProcess? Root { get; private set; }
    public AliveProcess? Child { get; private set; }
    public bool? RootMemberBeforeResume { get; private set; }
    public uint? PreviousSuspendCount { get; private set; }
    public bool? InitialTree { get; private set; }
    public bool? SameProcesses { get; private set; }
    public bool Recovered { get; private set; }
    public uint? RootExitCode { get; private set; }
    public uint? ChildExitCode { get; private set; }
    public uint? ActiveAfter { get; private set; }
    public bool Completed { get; private set; }
    public string? Failure { get; private set; }

    internal void Run()
    {
        try
        {
            Execute();
            Completed = true;
        }
        catch (Exception error) { Failure = error.Message; }
    }

    private void Execute()
    {
        if (LogicalProcessors != 16 || PageBytes != 4096)
            throw new InvalidOperationException("Unexpected test host");
        AvailablePhysicalBytes = MemoryLoad.CheckHeadroom(host: true);
        using var console = new ConPty(90, 24);
        using var port = new JobPort();
        using var job = new JobObject(maxProcesses: 2);
        port.Bind(job);
        CompletionKey = port.Key;
        Packets = port.Packets;
        job.Apply(500, limitMiB * 1024 * 1024);
        using var root = console.LaunchSuspended(shell, ParentLoad.Command(variant, Maximum));
        Root = AliveProcess.From(root.Lease);
        InheritedJob = JobObject.HasAnyJob(root.Lease);
        var assignment = job.Assign(root.Lease, queryOnly: false);
        if (!assignment.Success) throw new Win32Exception(assignment.Error);
        RootMemberBeforeResume = job.Contains(root.Lease);
        BeforeResume = job.Settings();
        BeforeUsage = job.Sample();
        if (RootMemberBeforeResume != true || job.Active() != 1 || !Valid(BeforeResume))
            throw new InvalidOperationException("Invalid policy before resume");
        PreviousSuspendCount = root.Resume();
        if (PreviousSuspendCount != 1) throw new InvalidOperationException("Unexpected suspend count");
        console.Output.Expect("AL-PARENT-WARMED", 0);
        ParentBefore = ParentLoad.Sample(job, root.Lease);
        MemoryLoad.CheckHeadroom(host: true);
        console.Send("h");
        console.Output.Expect("AL-PARENT-HELD", 0);
        ParentAfter = ParentLoad.Sample(job, root.Lease);
        console.Send("p");
        var hello = ControlledScript.ReadChild(console.Output);
        using var child = ProcessLease.Observe(hello.Pid);
        Child = AliveProcess.From(child);
        try
        {
            InitialTree = child.CreatedFileTime == hello.Created && Verify(job, root.Lease, child);
            if (InitialTree != true) throw new InvalidDataException("Unexpected child identity");
            var trace = new AllocationTrace(console, port, job, root.Lease, child, Points);
            trace.Run(Maximum);
            Recovered = true;
            AfterWork = job.Settings();
            AfterUsage = job.Sample();
            SameProcesses = Verify(job, root.Lease, child);
            if (!Valid(AfterWork) || SameProcesses != true)
                throw new InvalidOperationException("Job or process identity changed");
        }
        finally
        {
            job.Stop(79);
            RootExitCode = root.WaitForExit();
            ChildExitCode = child.WaitForExit();
            ActiveAfter = job.WaitForEmpty();
            Stream = console.Output.Snapshot();
            port.Drain("stopped", waitMs: 100);
        }
        if (RootExitCode != 79 || ChildExitCode != 79 || ActiveAfter != 0)
            throw new InvalidOperationException("Unconfirmed cleanup");
    }

    private bool Verify(JobObject job, ProcessLease root, ProcessLease child) =>
        root.Pid != child.Pid && !root.Exited(0) && !child.Exited(0) &&
        Root == AliveProcess.From(root) && Child == AliveProcess.From(child) &&
        job.Contains(root) && job.Contains(child) && job.Active() == 2;

    private bool Valid(JobSettings settings) =>
        settings.HardCap && settings.CpuRate == 500 && settings.MaxProcesses == 2 &&
        settings.KillOnClose && settings.CommitBytes == limitMiB * 1024 * 1024;
}
