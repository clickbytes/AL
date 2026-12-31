using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace AL.Memory;

/// <summary>Wrap the database keys once for the current Windows user. No key material goes into settings.</summary>
internal static unsafe partial class WindowsKey
{
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Blob(int length, byte* buffer)
    {
        public readonly int Length = length;
        public readonly byte* Buffer = buffer;
    }

    [LibraryImport("crypt32.dll")]
    private static partial int CryptProtectData(Blob* input, nint description, Blob* entropy, nint reserved,
        nint prompt, int flags, Blob* output);

    [LibraryImport("crypt32.dll")]
    private static partial int CryptUnprotectData(Blob* input, nint description, Blob* entropy, nint reserved,
        nint prompt, int flags, Blob* output);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);

    internal static byte[] Wrap(byte[] key) => Transform(key, true);
    internal static byte[] Unwrap(byte[] wrapped) => Transform(wrapped, false);

    private static byte[] Transform(byte[] data, bool protect)
    {
        const int noUi = 1;
        ReadOnlySpan<byte> purpose = "AL activity store"u8;
        fixed (byte* bytes = data, salt = purpose)
        {
            Blob input = new(data.Length, bytes), entropy = new(purpose.Length, salt), output = default;
            try
            {
                var done = protect
                    ? CryptProtectData(&input, 0, &entropy, 0, 0, noUi, &output)
                    : CryptUnprotectData(&input, 0, &entropy, 0, 0, noUi, &output);
                if (done == 0) throw new CryptographicException("AL Memory is unavailable for this Windows account.");
                return new ReadOnlySpan<byte>(output.Buffer, output.Length).ToArray();
            }
            finally
            {
                if (output.Buffer is not null)
                {
                    CryptographicOperations.ZeroMemory(new Span<byte>(output.Buffer, output.Length));
                    LocalFree((nint)output.Buffer);
                }
            }
        }
    }
}
