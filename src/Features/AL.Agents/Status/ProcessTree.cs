using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Agents;

/// <summary>
/// Ends one started process with everything it started, also after it has exited itself. A job object keeps the
/// descendants together; walking parent IDs would lose those whose parent is gone.
/// </summary>
internal sealed partial class ProcessTree : IDisposable
{
    private readonly Process root;
    private readonly SafeFileHandle? job;

    private ProcessTree(Process root, SafeFileHandle? job)
    {
        this.root = root;
        this.job = job;
    }

    internal static ProcessTree Of(Process process)
    {
        var job = CreateJobObject(0, 0);
        try
        {
            // A child started before this call stays outside; a CLI is still loading at this point.
            if (!job.IsInvalid && AssignProcessToJobObject(job, process.SafeHandle) != 0) return new(process, job);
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

    public void Dispose() => job?.Dispose();

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW")]
    private static partial SafeFileHandle CreateJobObject(nint attributes, nint name);

    [LibraryImport("kernel32.dll")]
    private static partial int AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [LibraryImport("kernel32.dll")]
    private static partial int TerminateJobObject(SafeFileHandle job, uint exitCode);
}
