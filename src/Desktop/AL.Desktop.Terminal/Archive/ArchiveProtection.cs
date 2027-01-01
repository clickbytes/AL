using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace AL.Desktop;

// Windows DPAPI binds each blob to the current user. AL stores no key.
internal static class ArchiveProtection
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Length; public nint Data; }

    [DllImport("crypt32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int CryptProtectData(ref Blob input, nint description, nint entropy, nint reserved,
        nint prompt, int flags, out Blob output);

    [DllImport("crypt32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int CryptUnprotectData(ref Blob input, nint description, nint entropy, nint reserved,
        nint prompt, int flags, out Blob output);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint LocalFree(nint memory);

    internal static byte[] Transform(byte[] data, bool protect)
    {
        const int noUi = 1;
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        var input = new Blob { Length = data.Length, Data = pin.AddrOfPinnedObject() };
        Blob output = default;
        try
        {
            var ok = protect ? CryptProtectData(ref input, 0, 0, 0, 0, noUi, out output)
                : CryptUnprotectData(ref input, 0, 0, 0, 0, noUi, out output);
            if (ok == 0) throw new CryptographicException("Cannot access the archive under this Windows account.");
            var result = new byte[output.Length];
            Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            pin.Free();
            if (output.Data != 0)
            {
                if (!protect) Marshal.Copy(new byte[output.Length], 0, output.Data, output.Length);
                LocalFree(output.Data);
            }
        }
    }
}
