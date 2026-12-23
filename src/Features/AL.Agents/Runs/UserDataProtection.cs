using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace AL.Agents;

/// <summary>Encrypts for the current Windows user, bound to one purpose.</summary>
internal sealed unsafe partial class UserDataProtection(byte[] purpose)
{
    private const int NoUserInterface = 1;

    internal byte[] Protect(byte[] data) => Transform(data, protect: true);

    /// <exception cref="CryptographicException">Another user, another purpose or changed data.</exception>
    internal byte[] Unprotect(byte[] data) => Transform(data, protect: false);

    private byte[] Transform(byte[] data, bool protect)
    {
        fixed (byte* bytes = data, entropy = purpose)
        {
            Blob input = new(data.Length, bytes), key = new(purpose.Length, entropy);
            Blob output = default;
            try
            {
                var done = protect
                    ? CryptProtectData(&input, null, &key, 0, 0, NoUserInterface, &output)
                    : CryptUnprotectData(&input, null, &key, 0, 0, NoUserInterface, &output);
                if (done == 0) throw new CryptographicException("The data cannot be read or written under this Windows account.");
                return new ReadOnlySpan<byte>(output.Data, output.Length).ToArray();
            }
            finally
            {
                if (output.Data is not null)
                {
                    new Span<byte>(output.Data, output.Length).Clear();
                    LocalFree((nint)output.Data);
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Blob(int length, byte* data)
    {
        public readonly int Length = length;
        public readonly byte* Data = data;
    }

    [LibraryImport("crypt32.dll")]
    private static partial int CryptProtectData(Blob* input, char* description, Blob* entropy, nint reserved, nint prompt, int flags, Blob* output);

    [LibraryImport("crypt32.dll")]
    private static partial int CryptUnprotectData(Blob* input, char** description, Blob* entropy, nint reserved, nint prompt, int flags, Blob* output);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
