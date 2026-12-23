namespace AL.Terminal;

/// <summary>What the adapters ask this computer, so that tests do not depend on what is installed.</summary>
internal interface IShellLocations
{
    string SystemDirectory { get; }
    string ProgramFiles { get; }

    /// <summary>The folder that a machine-wide Git for Windows installation registered, if any.</summary>
    string? GitInstallPath { get; }

    bool HasWslDistribution { get; }
    bool FileExists(string path);
}
