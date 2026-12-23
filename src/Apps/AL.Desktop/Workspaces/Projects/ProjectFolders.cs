using System.Security.Cryptography;
using System.Text;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The optional folder of a project, protected by the Windows account and bound to the project ID.</summary>
internal static class ProjectFolders
{
    private const string Format = "ALPF1";

    internal static byte[] Protect(Guid project, string folder)
    {
        if (!RecoveryFolder.IsAvailable(folder))
            throw new InvalidDataException("Choose an existing folder on a local fixed drive without redirects.");
        var bytes = Encoding.UTF8.GetBytes($"{Format}\n{project:D}\n{folder}");
        try { return ArchiveProtection.Transform(bytes, true); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    /// <summary>The folder may be gone since it was saved.</summary>
    internal static string Decode(Guid project, byte[] payload)
    {
        var plain = ArchiveProtection.Transform(payload, false);
        try
        {
            var fields = Encoding.UTF8.GetString(plain).Split('\n');
            if (fields.Length != 3 || fields[0] != Format || fields[1] != project.ToString("D") || fields[2].Any(char.IsControl))
                throw new InvalidDataException("Invalid project folder.");
            return fields[2];
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    /// <summary>A folder that cannot be decoded counts as not set.</summary>
    internal static IReadOnlyDictionary<Guid, string> Load()
    {
        var folders = new Dictionary<Guid, string>();
        foreach (var (project, payload) in WorkspaceStorage.ProjectFolders().Load())
            try { folders[project] = Decode(project, payload); }
            catch (Exception failure) when (failure is CryptographicException or InvalidDataException) { }
        return folders;
    }

    internal static void Save(Guid project, string? folder) =>
        WorkspaceStorage.ProjectFolders().Save(project, folder is null ? null : Protect(project, folder));

    /// <summary>The folder to propose for a new agent in this AL session, or null.</summary>
    internal static Task<string?> ProposedForAsync(Guid workspace) => Task.Run(() =>
    {
        try
        {
            return WorkspaceStorage.Projects().Load().Membership.TryGetValue(workspace, out var project) &&
                Load().TryGetValue(project, out var folder) && RecoveryFolder.IsAvailable(folder) ? folder : null;
        }
        // Without the proposal the user still chooses a folder.
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException
            or System.Data.Common.DbException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    });
}
