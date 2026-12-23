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
        CappedJobLimits? extensionLimits, TerminalJobLimits terminalLimits, Action<Stream> consume)
    {
        job = extensionLimits is { } capped ? ShellProcess.CreateCappedJob(capped) : ShellProcess.CreateJob(terminalLimits);
        try
        {
            resources = new(job, extensionLimits, terminalLimits);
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
                    verifyMembership: extensionLimits.HasValue);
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

    public bool TrySetCpuLimit(int basisPoints) => resources.TrySetCpuLimit(basisPoints);
    public TerminalResourceSnapshot ReadResources(bool available) => resources.Read(available);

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
