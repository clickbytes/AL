using System.Security.Cryptography;

namespace AL.Terminal;

// Windows 10's in-box conhost can consume DECSET 1049 without forwarding it to our VT state.
// A missing package component must not silently switch the implementation back to conhost.
internal static class ConsoleBackend
{
    internal static void Verify()
    {
        VerifyFile("conpty.dll", "E971856F89748DC3B458125E9AFDD79B5E9574A7C937676116D3CBBD3B71F492");
        VerifyFile(Path.Combine("x64", "OpenConsole.exe"),
            "B17E48B07EF153B420F0A6E178BACD31FB4C3390E21AE746586213FC0719A775");
    }

    private static void VerifyFile(string path, string expected)
    {
        try
        {
            using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, path));
            if (Convert.ToHexString(SHA256.HashData(file)) != expected)
                throw new InvalidDataException("console_package_mismatch");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException("console_package_unavailable", ex);
        }
    }
}
