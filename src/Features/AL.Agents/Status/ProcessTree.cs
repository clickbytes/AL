using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Agents;

/// <summary>
/// Ends one started process with everything it started, also after it has exited itself. A job object keeps the
/// descendants together; walking parent IDs would lose those whose parent is gone. Windows also ends them when the
/// last handle to the job closes, so none of them outlives this process.
/// </summary>
internal sealed partial class ProcessTree : IDisposable
{
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;

    private readonly Process root;
    private readonly SafeFileHandle? job;

    private ProcessTree(Process root, SafeFileHandle? job)
    {
        this.root = root;
        this.job = job;
    }

    internal static ProcessTree Of(Process process)
    {
        // Without security attributes the handle is not inherited, so no child can keep the job open.
        var job = CreateJobObject(0, 0);
        try
        {
            // A child started before this call stays outside; a CLI is still loading at this point.
            if (!job.IsInvalid && EndOnClose(job) && AssignProcessToJobObject(job, process.SafeHandle) != 0)
                return new(process, job);
        }
        catch (Exception failure) when (failure is InvalidOperationException or Win32Exception) { }
        job.Dispose();
        return new(process, null);
    }

    internal void End()
    {
        if (job is not null && TerminateJobObject(job, 1) != 0) return;
        try { root.Kill(entireProcessTree: true); }
        catch (Exception failure) when (failure is InvalidOperationException or Win32Exception or AggregateException) { }
    }

    /// <summary>Also ends what <see cref="End"/> has not.</summary>
    public void Dispose() => job?.Dispose();

    private static unsafe bool EndOnClose(SafeFileHandle job)
    {
        var limits = new ExtendedLimits { Basic = new() { LimitFlags = KillOnJobClose } };
        return SetInformationJobObject(job, ExtendedLimitInformation, &limits, (uint)sizeof(ExtendedLimits)) != 0;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW")]
    private static partial SafeFileHandle CreateJobObject(nint attributes, nint name);

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int SetInformationJobObject(SafeFileHandle job, int informationClass,
        ExtendedLimits* information, uint length);

    [LibraryImport("kernel32.dll")]
    private static partial int AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [LibraryImport("kernel32.dll")]
    private static partial int TerminateJobObject(SafeFileHandle job, uint exitCode);

    // The layouts of JOBOBJECT_BASIC_LIMIT_INFORMATION, IO_COUNTERS and JOBOBJECT_EXTENDED_LIMIT_INFORMATION.
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
}
