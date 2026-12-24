using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace AL.Runtime.Broker;

/// <summary>Which file a peer runs, as the system knows it. Nothing is read from the memory of the peer.</summary>
[SupportedOSPlatform("windows")]
internal static partial class PeerImage
{
    private const int Capacity = 32768;

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageNameW(SafeProcessHandle process, int flags,
        [Out] char[] path, ref int length);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] path, int length, int flags);

    internal static string PathOf(SafeProcessHandle process)
    {
        var path = new char[Capacity];
        int length = path.Length;
        if (!QueryFullProcessImageNameW(process, 0, path, ref length))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        return new(path, 0, length);
    }

    // Only the expected side is resolved. The system has resolved the image already, and following
    // its folder names again would let whoever owns those folders decide what they lead to.
    internal static bool Is(string image, string expected) =>
        string.Equals(image, expected, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(image, Resolved(expected), StringComparison.OrdinalIgnoreCase);

    // Junctions, substituted drives, short names and the long path prefix lead to one form.
    private static string? Resolved(string file)
    {
        try
        {
            using var handle = File.OpenHandle(file, share: FileShare.ReadWrite | FileShare.Delete);
            var path = new char[Capacity];
            int length = GetFinalPathNameByHandleW(handle, path, path.Length, 0);
            if (length <= 0 || length >= path.Length) return null;
            string final = new(path, 0, length);
            if (final.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) return @"\\" + final[8..];
            return final.StartsWith(@"\\?\", StringComparison.Ordinal) ? final[4..] : final;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
