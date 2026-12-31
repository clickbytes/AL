using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

internal sealed record AskAccountCheck(string Message, CliApprovalSnapshot? Review = null, bool Approved = false)
{
    internal static string Installations()
    {
        var path = DiscoveryController.PathEntries();
        var extensions = DiscoveryController.PathExtensions();
        var names = AgentCatalog.BuiltIn.Adapters.Where(adapter =>
            AgentExecutables.Find(adapter, path, extensions, RememberedApprovals.Open) is not null)
            .Select(adapter => adapter.DisplayName).ToArray();
        return names.Length == 0 ? "No supported CLI found." : $"Detected {string.Join(" and ", names)}.";
    }

    /// <summary>No inference or evidence. A new or changed file requires a separate click on its full identity.</summary>
    internal static async Task<AskAccountCheck> RunAsync(AgentProfile profile, CliApprovalSnapshot? reviewed,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var adapter = AgentCatalog.BuiltIn.Find(profile.AdapterId) ?? throw new AskFailure("Unsupported account.");
        AskProvider.EnsureCurrent(profile, adapter);
        var path = DiscoveryController.PathEntries();
        var extensions = DiscoveryController.PathExtensions();
        if (reviewed is not null)
        {
            if (reviewed.Candidate.ProviderId != adapter.Id ||
                CliDiscovery.Approve(reviewed, path, extensions) is null)
                return new("The file changed. Check it again.");
            token.ThrowIfCancellationRequested();
            string? problem = null;
            var saved = await RememberedApprovals.Open().ReviewAsync(reviewed, _ =>
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult<CliLaunchInput?>(new("", []));
            }, message => problem = message);
            if (saved is null || problem is not null) return new("Could not save this approval. Check Agent accounts.");
        }

        var (approval, changed) = await AgentStatusSources.FindRemembered(adapter, token);
        if (approval is null)
        {
            if (AgentExecutables.Find(adapter, path, extensions, RememberedApprovals.Open) is not { } entry ||
                CliDiscovery.PrepareApproval(entry, path, extensions) is not { } snapshot)
                return new($"Could not find a supported {adapter.DisplayName} executable. Check Agent accounts.");
            var notice = changed ? "The program changed." : "Review the program.";
            return new($"{notice} Approval applies to this executable throughout AL.\n" +
                $"{entry.FullPath}\nSHA-256 {snapshot.Identity.Sha256}", snapshot);
        }

        token.ThrowIfCancellationRequested();
        AskProvider.EnsureCurrent(profile, adapter);
        var result = await AgentStatusSources.CheckStatus(adapter, profile.Account, approval, token);
        return new(result?.State switch
        {
            AgentSignInState.SignedIn => "Signed in. Model access is checked when you ask.",
            AgentSignInState.SignedOut => "Signed out. Sign in through Agent accounts.",
            _ => "Could not verify sign-in. Check Agent accounts."
        }, Approved: reviewed is not null);
    }
}
