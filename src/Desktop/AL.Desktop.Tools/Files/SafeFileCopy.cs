using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace AL.Desktop;

/// <summary>
/// Copies a file through a temporary name in the target folder, so that the target is whole or absent. Windows does
/// the copying, which keeps timestamps, attributes and streams as File.Copy does.
/// </summary>
internal static partial class SafeFileCopy
{
    private const int FailIfExists = 0x1;
    private const int Continue = 0, Cancel = 1;
    private const int AccessDenied = 5, NotSameDevice = 17;

    private delegate int Progress(long totalBytes, long copiedBytes, long streamSize, long streamCopied, int stream,
        int reason, nint source, nint target, nint data);

    [LibraryImport("kernel32.dll", EntryPoint = "CopyFileExW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CopyFile(string source, string target, Progress progress, nint data, nint cancel,
        int flags);

    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFile(string source, string target, int flags);

    /// <summary>Never replaces a file. A cancelled or failed copy leaves nothing behind.</summary>
    /// <param name="copied">Receives the bytes done so far, on the thread that copies.</param>
    internal static void Copy(string source, string target, Action<long>? copied = null,
        CancellationToken cancellation = default)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $"~al-copy-{Guid.NewGuid():N}.tmp");
        try
        {
            CopyContents(source, temporary, copied, cancellation);
            cancellation.ThrowIfCancellationRequested();
            // Fails when a file has appeared under the name meanwhile.
            File.Move(temporary, target);
        }
        finally { Discard(temporary); }
    }

    /// <summary>Moves within one volume by renaming. False when the target is on another volume.</summary>
    internal static bool TryRename(string source, string target)
    {
        if (MoveFile(Long(source), Long(target), 0)) return true;
        var code = Marshal.GetLastPInvokeError();
        return code == NotSameDevice ? false : throw Error(code);
    }

    /// <summary>Deletes the original of a finished move, also when it is read-only.</summary>
    internal static void Remove(string source)
    {
        var attributes = File.GetAttributes(source);
        var writable = attributes & ~FileAttributes.ReadOnly;
        if (writable != attributes) File.SetAttributes(source, writable == 0 ? FileAttributes.Normal : writable);
        try { File.Delete(source); }
        catch
        {
            File.SetAttributes(source, attributes);
            throw;
        }
    }

    private static void CopyContents(string source, string target, Action<long>? copied, CancellationToken cancellation)
    {
        // An exception must not pass through Windows, so it is carried over the call.
        Exception? failure = null;
        Progress progress = (_, bytes, _, _, _, _, _, _, _) =>
        {
            try { copied?.Invoke(bytes); }
            catch (Exception error) { failure = error; }
            return failure is null && !cancellation.IsCancellationRequested ? Continue : Cancel;
        };
        if (CopyFile(Long(source), Long(target), progress, 0, 0, FailIfExists)) return;
        var code = Marshal.GetLastPInvokeError();
        if (failure is not null) ExceptionDispatchInfo.Throw(failure);
        cancellation.ThrowIfCancellationRequested();
        throw Error(code);
    }

    private static void Discard(string temporary)
    {
        try
        {
            if (!File.Exists(temporary)) return;
            // The copy of a read-only file is read-only and could not be deleted.
            File.SetAttributes(temporary, FileAttributes.Normal);
            File.Delete(temporary);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("A temporary copy stays behind: {0}", failure.Message);
        }
    }

    // .NET adds this prefix to long paths by itself. Windows functions called directly need it.
    private static string Long(string path) =>
        path.Length < 248 || path.StartsWith(@"\\", StringComparison.Ordinal) ? path : @"\\?\" + path;

    private static Exception Error(int code)
    {
        var message = new Win32Exception(code).Message;
        return code == AccessDenied ? new UnauthorizedAccessException(message) : new IOException(message);
    }
}
