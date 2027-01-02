using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

internal sealed record AskProfile(Guid AccountId, string Model);
internal sealed class AskFailure(string message) : InvalidOperationException(message);

/// <summary>One chosen account per question. Discovering or checking an account never sends evidence.</summary>
internal sealed class AskProvider(AgentAccounts accounts)
{
    private static readonly SemaphoreSlim Slot = new(1, 1);

    internal string Label(AskProfile profile)
    {
        if (Find(profile.AccountId) is not { } account) return "Unavailable account";
        var label = accounts.Label(account);
        return string.IsNullOrEmpty(profile.Model) ? label : $"{label} · {profile.Model}";
    }

    private AgentProfile? Find(Guid id) => accounts.Profiles.FirstOrDefault(profile => profile.Id == id);

    internal static IReadOnlyList<AskSource> SelectSources(IReadOnlyList<AskSource> sources) =>
        AskEvidence.Select(sources);

    /// <summary>The only way to a provider's program. Only the sharing policy can make the permit.</summary>
    internal Task<AskAnswer> AskAsync(SharingPolicy.Permit permit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (permit.NeedsPreview) throw new InvalidOperationException("The sources were not reviewed.");
        var profile = permit.Provider;
        // Take the immutable UI snapshot before leaving the UI thread.
        var account = Find(profile.AccountId) ?? throw Missing();
        if (!AgentAnswerCommand.ValidModel(profile.Model)) throw new AskFailure("Check the selected model name.");
        return AnswerAsync(account.AdapterId, permit.Question, permit.Sources, (request, ct) =>
            Task.Run(() => RunAsync(account, profile.Model, request, ct), ct), token, permit.IsGlobal);
    }

    internal static async Task<AskAnswer> AnswerAsync(string adapterId, string question, IReadOnlyList<AskSource> sources,
        Func<string, CancellationToken, Task<string?>> run, CancellationToken token, bool global = false)
    {
        token.ThrowIfCancellationRequested();
        if (global && sources.Count != 0) throw new AskFailure("Global questions cannot include project sources.");
        var selected = SelectSources(sources);
        var request = global ? AskEvidence.GlobalRequest(question) : AskEvidence.Request(question, selected);
        // Never queue a disclosure behind another window. Its preview may no longer be current.
        if (!await Slot.WaitAsync(0, token)) throw new AskFailure("A question is already in progress.");
        try
        {
            var output = await run(request, token);
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(output))
                throw new AskFailure("No answer. Check the CLI version, model and account sign-in.");
            return AskAnswerReader.Read(adapterId, output, selected);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (AskFailure) { throw; }
        catch (TimeoutException) { throw new AskFailure("The provider timed out."); }
        // Raw exceptions can quote credentials, file names, questions and replies.
        catch (Exception) { throw new AskFailure("Could not run the selected provider. Check the account in Settings."); }
        finally { Slot.Release(); }
    }

    private static async Task<string?> RunAsync(AgentProfile account, string model, string request, CancellationToken token)
    {
        var adapter = AgentCatalog.BuiltIn.Find(account.AdapterId) ?? throw Missing();
        var approval = (await AgentStatusSources.FindRemembered(adapter, token)).Approval ??
            throw new AskFailure("Review and approve the current program in Settings before asking.");
        var answer = await AgentStatusSources.WhileApprovedAsync(approval, async () =>
        {
            EnsureCurrent(account, adapter);
            return new Reply(await AgentAnswerCommand.RunAsync(adapter, account.Account, approval.Candidate.FullPath,
                model, request, token));
        });
        return answer is null ? throw new AskFailure("The approved program changed. Check the account again.") : answer.Text;
    }

    private sealed record Reply(string? Text);

    internal static void EnsureCurrent(AgentProfile account, IAgentAdapter adapter)
    {
        if (account.AdapterId != adapter.Id || AgentProfileStore.OpenDefault().Find(account.Id) != account ||
            account.Account is not ConfigDirectoryAccount config || !AgentProfileDirectory.IsAvailable(config.Directory))
            throw Missing();
        if (AgentLoginSettings.Read(adapter, account.Account) is not
            { Unreadable: false, ManagedUnreadable: false, Overrides.Count: 0, ManagedOverrides.Count: 0 })
            throw new AskFailure("Account settings may redirect sign-in. Review this account in Agent accounts.");
    }

    private static AskFailure Missing() => new("The selected account changed or is unavailable. Select it again in Settings.");
}
