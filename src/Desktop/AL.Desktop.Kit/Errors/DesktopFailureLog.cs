using System.Reflection;
using AL.FailureLog;

namespace AL.Desktop;

internal static class DesktopFailureLog
{
    /// <summary>Null when Windows gives no data folder; the log must not land in the current folder.</summary>
    internal static FailureLogFile? Open()
    {
        var folder = FailureLogLocation.Folder();
        if (!Path.IsPathFullyQualified(folder)) return null;
        var build = typeof(DesktopFailureLog).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        return new(Path.Combine(folder, FailureLogLocation.Desktop), build);
    }
}
