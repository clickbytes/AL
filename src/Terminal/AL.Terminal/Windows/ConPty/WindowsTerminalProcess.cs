using System.ComponentModel;
using System.Runtime.InteropServices;
using AL.Session.Contracts;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal sealed class WindowsTerminalProcess : ITerminalProcess
{
    private readonly SafeFileHandle job;
    private readonly SafeProcessHandle process;
    private readonly ConsolePipes pipes;
    private readonly WindowsJobResources resources;

    internal WindowsTerminalProcess(ProcessLaunch launch, int columns, int rows, CancellationToken ct,
        TerminalJobLimits? extensionLimits, TerminalJobLimits? accountLimits, Action<Stream> consume)
    {
        job = ShellProcess.CreateJob(extensionLimits ?? accountLimits ?? TerminalJobLimits.None);
        try
        {
            resources = new(job, extensionLimits, accountLimits);
            pipes = ConsolePipes.Open((short)columns, (short)rows);
            try
            {
                Drain = Task.Factory.StartNew(() => consume(pipes.Output), CancellationToken.None,
                    TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            catch
            {
                pipes.Input.Dispose();
                pipes.Output.Dispose();
                pipes.Handle.Dispose();
                throw;
            }
            try
            {
                (process, ProcessId, StartedUtcTicks) = ShellProcess.Launch(pipes.Handle, job, launch, ct,
                    verifyMembership: extensionLimits is not null);
            }
            catch
            {
                job.Dispose();
                pipes.Handle.Dispose();
                pipes.Input.Dispose();
                Drain.GetAwaiter().GetResult();
                throw;
            }
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    public int ProcessId { get; }
    public long StartedUtcTicks { get; }
    public bool HasExited => Native.WaitForSingleObject(process, 0) == 0;
    public int? ExitCode => HasExited && Native.GetExitCodeProcess(process, out var code) != 0 ? unchecked((int)code) : null;
    public int? ProcessCount => resources.ReadProcessCount();
    public Task Drain { get; }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct) =>
        pipes.Input.WriteAsync(bytes, ct);

    public void Resize(int columns, int rows) =>
        Marshal.ThrowExceptionForHR(Native.ResizePseudoConsole(pipes.Handle, new((short)columns, (short)rows)));

    public bool TrySetLimits(TerminalJobLimits limits) => resources.TrySetLimits(limits);
    public TerminalResourceSnapshot ReadResources(bool available) => resources.Read(available);

    public async Task StopProgramsAsync(CancellationToken ct)
    {
        using var programs = JobProcesses.Open(job);
        if (Native.TerminateJobObject(job, 1) == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
        // Wait for the whole job rather than just the root shell. The console can be closed separately.
        while (true)
        {
            if (Native.QueryInformationJobObject(job, Native.JobBasicAccountingInformation,
                out Native.JobAccounting usage, (uint)Marshal.SizeOf<Native.JobAccounting>(), 0) == 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            if (usage.ActiveProcesses == 0) break;
            await Task.Delay(10, ct).ConfigureAwait(false);
        }
        await programs.WaitForEndAsync(ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            try { pipes.Input.Dispose(); }
            finally
            {
                job.Dispose();
                pipes.Handle.Dispose();
                await Drain.ConfigureAwait(false);
            }
        }
        finally { process.Dispose(); }
    }
}
