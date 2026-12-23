using System.Globalization;
using AL.Discovery;

namespace AL.Desktop;

/// <summary>Words what the review says about an earlier approval of the same path.</summary>
internal static class ApprovalNotice
{
    internal static string Describe(CliApprovalComparison comparison, CliFileIdentity current) => comparison switch
    {
        { Store: CliApprovalStoreState.Damaged } =>
            "The saved approvals file is damaged or unreadable. Nothing counts as approved, and this decision will not be saved.",
        { Store: CliApprovalStoreState.Unsupported } =>
            "This version of AL cannot read the saved approvals. Nothing counts as approved, and this decision will not be saved.",
        { Change: CliApprovalChange.Unchanged } => "This file is already approved.",
        { Change: CliApprovalChange.Changed, Previous: { } previous } =>
            $"This file changed since you approved it.\nApproved: {Identity(previous)}\nNow: {Identity(current)}",
        _ => ""
    };

    private static string Identity(CliFileIdentity identity) => string.Create(CultureInfo.CurrentCulture,
        $"{identity.Size:N0} bytes · {identity.LastWriteUtc:yyyy-MM-dd HH:mm:ss} UTC · SHA-256 {identity.Sha256[..12]}");
}
