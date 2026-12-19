using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace AL.PtyProbe;

internal sealed class ResourceTrial(string mode, string pwsh)
{
    private const uint StopCode = 79;
    private const uint CommitBytes = 384 * 1024 * 1024;

    public DateTime Started { get; } = DateTime.UtcNow;
    public string Mode => mode;
    public string Os => Environment.OSVersion.VersionString;
    public string Runtime => RuntimeInformation.FrameworkDescription;
    public string? Pwsh => FileVersionInfo.GetVersionInfo(pwsh).ProductVersion;
    public string ProbeSha256 => Convert.ToHexString(SHA256.HashData(
        File.ReadAllBytes(typeof(ResourceTrial).Assembly.Location)));
    public uint LogicalProcessors { get; } = Native.GetActiveProcessorCount(ushort.MaxValue);
    public ulong? AvailablePhysicalBytes { get; private set; }
    public bool? InheritedJob { get; private set; }
    public JobSettings? BeforeResume { get; private set; }
    public bool? RootMemberBeforeResume { get; private set; }
    public uint? PreviousSuspendCount { get; private set; }
    public uint? RootPid { get; private set; }
    public uint? ChildPid { get; private set; }
    public string? RootCreatedFileTime { get; private set; }
    public string? ChildCreatedFileTime { get; private set; }
    public bool? ChildMember { get; private set; }
    public uint? ActiveWithChild { get; private set; }
    public CpuMeasurement? Cpu { get; private set; }
    public MemoryMeasurement? Memory { get; private set; }
    public MemoryDiagnostic? Diagnostic { get; private set; }
    public object? Visits { get; private set; }
    public JobSettings? AfterWork { get; private set; }
    public bool? SameProcesses { get; private set; }
    public uint? RootExitCode { get; private set; }
    public uint? ChildExitCode { get; private set; }
    public uint? ActiveAfter { get; private set; }
    public byte[]? Stream { get; private set; }
    public string Status { get; private set; } = "FAIL";
    public string? Failure { get; private set; }

    internal static int Run(string mode, string pwsh)
    {
        var trial = new ResourceTrial(mode, pwsh);
        try
        {
            trial.Execute();
            trial.Status = "PASS";
        }
        catch (Exception error)
        {
            trial.Failure = error.Message;
        }
        var format = new JsonSerializerOptions { WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        Console.WriteLine(JsonSerializer.Serialize(trial, format));
        return trial.Status == "PASS" ? 0 : 1;
    }

    private void Execute()
    {
        if (LogicalProcessors != 16)
            throw new InvalidOperationException("This experiment is registered for 16 logical processors");
        AvailablePhysicalBytes = MemoryLoad.CheckHeadroom(host: true);
        uint rate = mode is "cpu15" or "session15" ? 1500U : 500U;
        using var script = mode == "owner" ? null : new ControlledScript();
        using var console = new ConPty(90, 24);
        using var job = new JobObject(maxProcesses: 2);
        job.Apply(rate, CommitBytes);
        var task = mode switch
        {
            "memory" => "--load-memory",
            "memory-detail" => "--load-detail",
            "combined" => "--load-combined",
            _ => "--load-cpu"
        };
        using var root = console.LaunchSuspended(pwsh, script?.ArgsFor(task) ?? ControlledScript.ChildOnly(task));
        Admit(job, root, rate);
        var reported = ControlledScript.ReadChild(console.Output);
        using var child = ProcessLease.Observe(reported.Pid);
        ChildPid = child.Pid;
        ChildCreatedFileTime = child.CreatedFileTime.ToString();
        ChildMember = job.Contains(child);
        ActiveWithChild = job.Active();
        if (child.CreatedFileTime != reported.Created || ChildMember != true ||
            ActiveWithChild != 2 || script?.Entered() == false || !VerifyTree(job, root.Lease, child))
            throw new InvalidDataException("Child identity or job membership mismatch");

        try
        {
            console.Send("g");
            Exercise(console, job, rate, root.Lease, child);
            AfterWork = job.Settings();
            SameProcesses = VerifyTree(job, root.Lease, child);
            Memory?.Validate(CommitBytes);
            if (SameProcesses != true || !Valid(AfterWork, rate))
                throw new InvalidDataException("Tree or settings changed");
        }
        finally
        {
            job.Stop(StopCode);
            RootExitCode = root.WaitForExit();
            ChildExitCode = child.WaitForExit();
            ActiveAfter = job.WaitForEmpty();
            Stream = console.Output.Snapshot();
        }
        if (RootExitCode != StopCode || ChildExitCode != StopCode || ActiveAfter != 0)
            throw new InvalidDataException("Unexpected termination or remaining processes");
    }

    private void Admit(JobObject job, ConsoleProcess root, uint rate)
    {
        RootPid = root.Pid;
        RootCreatedFileTime = root.Lease.CreatedFileTime.ToString();
        InheritedJob = JobObject.HasAnyJob(root.Lease);
        var assignment = job.Assign(root.Lease, queryOnly: false);
        if (!assignment.Success) throw new System.ComponentModel.Win32Exception(assignment.Error);
        RootMemberBeforeResume = job.Contains(root.Lease);
        BeforeResume = job.Settings();
        if (RootMemberBeforeResume != true || job.Active() != 1 || !Valid(BeforeResume, rate))
            throw new InvalidDataException("Pre-resume policy check failed");
        PreviousSuspendCount = root.Resume();
        if (PreviousSuspendCount != 1) throw new InvalidDataException("Invalid suspend count");
    }

    private static bool Valid(JobSettings settings, uint rate) =>
        settings.HardCap && settings.CpuRate == rate && settings.CommitBytes == CommitBytes &&
        settings.PeakJobMemoryUsed <= CommitBytes && settings.KillOnClose && settings.MaxProcesses == 2;

    private bool VerifyTree(JobObject job, ProcessLease root, ProcessLease child) =>
        child.Pid != root.Pid && !child.Exited(0) && !root.Exited(0) &&
        job.Contains(root) && job.Contains(child) &&
        root.CreatedFileTime.ToString() == RootCreatedFileTime &&
        child.CreatedFileTime.ToString() == ChildCreatedFileTime;

    private void Exercise(ConPty console, JobObject job, uint rate, ProcessLease root, ProcessLease child)
    {
        if (mode is "memory" or "memory-detail")
        {
            if (mode == "memory-detail")
            {
                Diagnostic = new MemoryDiagnostic();
                Diagnostic.Measure(console, job, root, child);
            }
            Memory = MemoryMeasurement.Read(job, console.Output);
            return;
        }
        console.Output.Expect("AL-COUNT:", 0);
        if (mode == "owner")
        {
            OwnerHandshake.Signal(console.Output, job.Settings(), root, child);
            throw new InvalidOperationException("Supervisor cancelled the crash");
        }
        if (mode is "cpu5" or "cpu15" or "combined")
        {
            Cpu = new CpuMeasurement();
            Cpu.Measure(job, console.Output, LogicalProcessors, rate);
        }
        if (mode is "session" or "session15" or "combined")
        {
            Visits = SessionClient.Exercise(root.Pid, child.Pid,
                () => CpuMeasurement.LastCounter(console.Output), key =>
                {
                    var offset = console.Output.Length;
                    console.Send(key.ToString());
                    console.Output.Expect($"AL-ACK-{key}", offset);
                    return true;
                }, mode == "combined" ? WhileDetached : null);
        }

        void WhileDetached()
        {
            if (!VerifyTree(job, root, child)) throw new InvalidDataException("Process identity lost");
            console.Send("m");
            Diagnostic = new MemoryDiagnostic();
            Diagnostic.Measure(console, job, root, child);
            Memory = MemoryMeasurement.Read(job, console.Output);
            if (!VerifyTree(job, root, child)) throw new InvalidDataException("Tree lost after allocation");
        }
    }
}
