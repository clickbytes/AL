using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace AL.PtyProbe;

internal sealed class CrashSupervisor
{
    public DateTime Started { get; } = DateTime.UtcNow;
    public string Status { get; private set; } = "FAIL";
    public string? Failure { get; private set; }
    public OwnerHandshake? BeforeCrash { get; private set; }
    public bool? RejectedStale { get; private set; }
    public bool? AcceptedCurrent { get; private set; }
    public int Operations { get; private set; }
    public bool LiveBeforeCrash { get; private set; }
    public int? OwnerExitCode { get; private set; }
    public uint? RootExitCode { get; private set; }
    public uint? ChildExitCode { get; private set; }
    public double? OwnerExitMs { get; private set; }
    public double? RootExitMs { get; private set; }
    public double? ChildExitMs { get; private set; }
    public List<uint> EmergencyStops { get; } = [];

    internal static int Run(string pwsh)
    {
        var result = new CrashSupervisor();
        try
        {
            result.Execute(pwsh);
            result.Status = "PASS";
        }
        catch (Exception error)
        {
            result.Failure = error.Message;
        }
        Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions {
            WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }));
        return result.Status == "PASS" ? 0 : 1;
    }

    private void Execute(string pwsh)
    {
        using var owner = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) {
            ArgumentList = { "--crash-owner", pwsh },
            RedirectStandardInput = true, RedirectStandardOutput = true,
            UseShellExecute = false, CreateNoWindow = true
        }) ?? throw new IOException("Owner failed to start");
        try
        {
            var line = owner.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(12))
                .GetAwaiter().GetResult() ?? throw new EndOfStreamException("No owner handshake");
            var hello = JsonSerializer.Deserialize<OwnerHandshake>(line)
                ?? throw new InvalidDataException("Invalid owner handshake");
            BeforeCrash = hello;
            if (hello.Owner.Pid != owner.Id || hello.Owner.Created() != owner.StartTime.ToFileTimeUtc() ||
                hello.Settings is not { KillOnClose: true, MaxProcesses: 2, CpuRate: 500,
                    HardCap: true, CommitBytes: 402653184 } ||
                hello.InitialCounter <= 0 || hello.NextCounter <= hello.InitialCounter)
                throw new InvalidDataException("Owner identity, limits or progress invalid");

            using var root = ProcessLease.Observe(hello.Root.Pid);
            using var child = ProcessLease.Observe(hello.Child.Pid);
            CheckIdentity(child, hello.Child);
            LiveBeforeCrash = root.TryOperate(hello.Root.Pid, hello.Root.Created(), () => { }) &&
                child.TryOperate(hello.Child.Pid, hello.Child.Created(), () => { }) &&
                !owner.HasExited;
            if (!LiveBeforeCrash) throw new InvalidDataException("Tree not live before owner crash");

            try
            {
                var timer = Stopwatch.StartNew();
                owner.Kill(); // Only this owner, never Process.Kill(entireProcessTree: true).
                ObserveShutdown(timer, owner, root, child);
            }
            finally
            {
                try { Rescue(child, hello.Child); }
                finally { Rescue(root, hello.Root); }
            }
        }
        finally
        {
            if (!owner.HasExited)
            {
                owner.StandardInput.Close();
                if (!owner.WaitForExit(5000))
                {
                    EmergencyStops.Add((uint)owner.Id);
                    owner.Kill();
                    if (!owner.WaitForExit(5000)) throw new TimeoutException("Owner cleanup timeout");
                }
            }
        }
    }

    private void CheckIdentity(ProcessLease child, ProcessIdentity current)
    {
        void ReadIdentity()
        {
            Operations++;
            if (child.CreatedFileTime != current.Created()) throw new InvalidDataException("Identity changed");
        }
        RejectedStale = !child.TryOperate(current.Pid, checked(current.Created() + 1), ReadIdentity);
        if (RejectedStale != true || Operations != 0) throw new InvalidDataException("Stale identity accepted");
        AcceptedCurrent = child.TryOperate(current.Pid, current.Created(), ReadIdentity);
        if (AcceptedCurrent != true || Operations != 1) throw new InvalidDataException("Current identity rejected");
    }

    private void ObserveShutdown(Stopwatch timer, Process owner, ProcessLease root, ProcessLease child)
    {
        while (timer.ElapsedMilliseconds < 5000)
        {
            if (OwnerExitMs == null && owner.HasExited) OwnerExitMs = timer.Elapsed.TotalMilliseconds;
            if (RootExitMs == null && root.Exited(0)) RootExitMs = timer.Elapsed.TotalMilliseconds;
            if (ChildExitMs == null && child.Exited(0)) ChildExitMs = timer.Elapsed.TotalMilliseconds;
            if (OwnerExitMs != null && RootExitMs != null && ChildExitMs != null) break;
            Thread.Sleep(1);
        }
        if (OwnerExitMs is null or > 5000 || RootExitMs is null or > 5000 || ChildExitMs is null or > 5000)
            throw new TimeoutException("Owner or tree survived deadline");
        OwnerExitCode = owner.ExitCode;
        RootExitCode = root.WaitForExit();
        ChildExitCode = child.WaitForExit();
        if (OwnerExitCode == 0) throw new InvalidDataException("Owner exited normally");
    }

    private void Rescue(ProcessLease observed, ProcessIdentity identity)
    {
        if (observed.Exited(0)) return;
        // Never acquire termination rights for a normal run. Recheck the new handle on failure.
        EmergencyStops.Add(observed.Pid);
        const uint Rights = 0x100000 | 0x1000 | 1; // synchronize, query limited, terminate
        var opened = Native.OpenProcess(Rights, 0, observed.Pid);
        if (opened.IsInvalid)
        {
            if (observed.Exited(0)) return;
            throw new Win32Exception();
        }
        using var target = new ProcessLease(opened, observed.Pid);
        if (!target.TryOperate(identity.Pid, identity.Created(), () =>
        {
            if (Native.TerminateProcess(target.Handle, 81) == 0 && !target.Exited(0))
                throw new Win32Exception();
        }) && !observed.Exited(0))
            throw new InvalidDataException("Refusing emergency cleanup of a different process");
        observed.WaitForExit();
    }
}
