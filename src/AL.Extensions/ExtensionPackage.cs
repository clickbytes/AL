using System.Security.Cryptography;

namespace AL.Extensions;

public sealed record ExtensionPackage(string Root, ExtensionRegistration Registration,
    string ManifestSha256, string ExecutableSha256)
{
    private static readonly ExtensionHostPolicy Policy = new(new Version(1, 0),
        new ExtensionProtocolRange(1, 0, 0), new ExtensionLimits(500, 384 * 1024 * 1024, 2));

    public static ExtensionPackage Read(string root)
    {
        using var locked = Open(root);
        return locked.Package;
    }

    public static PackageLease Open(string root)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("External worker activation is Windows-only.");
        if (root is not { Length: >= 3 and <= 4096 } || !char.IsAsciiLetter(root[0]) ||
            root[1] != ':' || root[2] is not ('\\' or '/') ||
            new DriveInfo(root[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
            throw new InvalidDataException("A local package directory is required.");
        var safeRoot = ExtensionPackagePaths.ValidateRoot(root);
        var manifestPath = ExtensionPackagePaths.RequireFile(safeRoot, "manifest.json");
        var manifest = File.Open(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        FileStream? executable = null;
        try
        {
            if (manifest.Length is <= 0 or > ExtensionManifestReader.MaximumManifestBytes)
                throw new InvalidDataException("Extension manifest size is invalid.");
            var content = new byte[checked((int)manifest.Length)];
            manifest.ReadExactly(content);
            var registration = ExtensionManifestReader.Read(content, safeRoot, "win-x64", Policy);
            executable = File.Open(registration.ExecutablePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (executable.Length is <= 0 or > 128 * 1024 * 1024)
                throw new InvalidDataException("Extension executable size is invalid.");
            return new PackageLease(new ExtensionPackage(safeRoot, registration,
                Convert.ToHexString(SHA256.HashData(content)), Convert.ToHexString(SHA256.HashData(executable))),
                manifest, executable);
        }
        catch
        {
            executable?.Dispose();
            manifest.Dispose();
            throw;
        }
    }

    public sealed class PackageLease(ExtensionPackage package, FileStream manifest, FileStream executable) : IDisposable
    {
        public ExtensionPackage Package { get; } = package;

        public void Dispose()
        {
            executable.Dispose();
            manifest.Dispose();
        }
    }
}
