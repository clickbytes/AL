namespace AL.Desktop;

/// <summary>Joins the chosen parent folder and account name into the folder that will be created.</summary>
internal static class NewAccountFolder
{
    internal static bool TryBuild(string parent, string name, out string directory, out string error)
    {
        directory = "";
        var folder = name.Trim();
        var root = parent.Trim();
        if (folder.Length == 0) error = "Enter a name.";
        else if (folder.EndsWith('.') || folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            error = "The name is also the folder name. It cannot end with a dot or contain \\ / : * ? \" < > |.";
        else if (!Path.IsPathFullyQualified(root)) error = "Choose a parent folder with a full path.";
        else
        {
            directory = Path.Combine(root, folder);
            error = "";
        }
        return error.Length == 0;
    }
}
