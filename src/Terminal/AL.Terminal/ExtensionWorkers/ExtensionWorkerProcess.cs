using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

/// <summary>Owns a Windows external worker and its redirected byte streams.</summary>
public sealed class ExtensionWorkerProcess : IAsyncDisposable
{
    private readonly SafeFileHandle job;
    private readonly SafeProcessHandle process;
    private readonly object lifecycle = new();
    private Task? disposal;

    private ExtensionWorkerProcess(SafeFileHandle job, SafeProcessHandle process, int pid, Stream input, Stream output)
    {
        this.job = job;
        this.process = process;
        ProcessId = pid;
        Input = input;
        Output = output;
    }

    /// <summary>Parent writes to the worker's standard input.</summary>
    public Stream Input { get; }
    /// <summary>Parent reads the worker's standard output.</summary>
    public Stream Output { get; }
    public int ProcessId { get; }
    public bool HasExited
    {
        get
        {
            lock (lifecycle)
                return process.IsClosed || Native.WaitForSingleObject(process, 0) == 0;
        }
    }

    /// <summary>Starts a file that the caller has separately verified and authorized.</summary>
    public static ExtensionWorkerProcess Start(string executable, string workingDirectory, int cpuBasisPoints,
        long memoryBytes, int processes)
    {
        var limits = ShellProcess.ValidateCappedJob(cpuBasisPoints, memoryBytes, processes);
        var launch = CommandLaunch.Prepare(executable, [], workingDirectory);
        var job = ShellProcess.CreateCappedJob(limits);
        ExtensionWorkerPipe? stdin = null, stdout = null;
        bool started = false;
        try
        {
            stdin = ExtensionWorkerPipe.Open(PipeDirection.Out, PipeDirection.In);
            stdout = ExtensionWorkerPipe.Open(PipeDirection.In, PipeDirection.Out);
            using var error = ExtensionWorkerPipe.OpenNull();
            using var childInput = stdin.Worker;
            using var childOutput = stdout.Worker;
            var (process, id) = Launch(launch, job, childInput.SafePipeHandle, childOutput.SafePipeHandle, error);
            var worker = new ExtensionWorkerProcess(job, process, id, stdin.Parent, stdout.Parent);
            started = true;
            return worker;
        }
        finally
        {
            if (!started)
            {
                job.Dispose();
                stdin?.Worker.Dispose();
                stdin?.Parent.Dispose();
                stdout?.Worker.Dispose();
                stdout?.Parent.Dispose();
            }
        }
    }

    private static unsafe (SafeProcessHandle Process, int Id) Launch(ProcessLaunch launch, SafeFileHandle job,
        SafePipeHandle input, SafePipeHandle output, SafeFileHandle error)
    {
        const nuint handleList = 0x20002, jobList = 0x2000D;
        const uint extendedStartupInfo = 0x80000, createSuspended = 4, useStdHandles = 0x100;
        const uint unicodeEnvironment = 0x400, detachedProcess = 8;
        nuint bytes = 0;
        Native.InitializeProcThreadAttributeList(0, 2, 0, ref bytes);
        if (bytes == 0) throw new Win32Exception();
        var attributes = Marshal.AllocHGlobal(checked((nint)bytes));
        bool initialized = false;
        try
        {
            if (Native.InitializeProcThreadAttributeList(attributes, 2, 0, ref bytes) == 0)
                throw new Win32Exception();
            initialized = true;
            nint* handles = stackalloc nint[] { input.DangerousGetHandle(), output.DangerousGetHandle(), error.DangerousGetHandle() };
            nint jobHandle = job.DangerousGetHandle();
            if (Native.UpdateProcThreadAttribute(attributes, 0, handleList, (nint)handles, (nuint)(3 * IntPtr.Size), 0, 0) == 0 ||
                Native.UpdateProcThreadAttribute(attributes, 0, jobList, (nint)(&jobHandle), (nuint)IntPtr.Size, 0, 0) == 0)
                throw new Win32Exception();

            var startup = new Native.StartupInfoEx
            {
                Size = (uint)sizeof(Native.StartupInfoEx), Attributes = attributes, Flags = useStdHandles,
                Input = handles[0], Output = handles[1], Error = handles[2]
            };
            fixed (char* command = launch.CommandLine, environment = launch.Environment)
            {
                if (Native.CreateProcessW(launch.Executable, command, 0, 0, 1,
                    extendedStartupInfo | createSuspended | unicodeEnvironment | detachedProcess,
                    (nint)environment, launch.WorkingDirectory, ref startup, out var info) == 0)
                    throw new Win32Exception();
                using var thread = new SafeWaitHandle(info.Thread, true);
                var process = new SafeProcessHandle(info.Process, true);
                try
                {
                    if (Native.IsProcessInJob(process, job, out var inJob) == 0) throw new Win32Exception();
                    if (inJob == 0) throw new InvalidOperationException("The extension worker was not assigned to its job.");
                    var suspended = Native.ResumeThread(thread);
                    if (suspended == uint.MaxValue) throw new Win32Exception();
                    if (suspended != 1) throw new InvalidOperationException("Unexpected worker suspend count.");
                    return (process, (int)info.Pid);
                }
                catch
                {
                    Native.TerminateProcess(process, 1);
                    process.Dispose();
                    throw;
                }
            }
        }
        finally
        {
            if (initialized) Native.DeleteProcThreadAttributeList(attributes);
            Marshal.FreeHGlobal(attributes);
            GC.KeepAlive(input);
            GC.KeepAlive(output);
            GC.KeepAlive(error);
            GC.KeepAlive(job);
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (lifecycle)
            return new ValueTask(disposal ??= Task.Run(Close));
    }

    private void Close()
    {
        try
        {
            job.Dispose();
            Input.Dispose();
            Output.Dispose();
            var exit = Native.WaitForSingleObject(process, 5000);
            if (exit == uint.MaxValue) throw new Win32Exception();
            if (exit != 0) throw new TimeoutException("The worker did not exit after its job was closed.");
        }
        finally
        {
            lock (lifecycle) process.Dispose();
        }
    }
}
