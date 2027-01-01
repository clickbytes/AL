using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// What is read about a terminal without changing it. A reply for a connection or an attachment that is gone is
/// dropped.
/// </summary>
internal sealed class SessionReader(SessionConnection host, AttachmentState state, Func<long> activation,
    SessionCommands commands, CancellationToken lifetime, SessionReport report)
{
    /// <summary>A later answer is no answer: the person is asked instead.</summary>
    internal TimeSpan IdleAnswerLimit { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Null when the host cannot tell, refused, failed or did not answer in time.</summary>
    internal async Task<bool?> ReadIdleAsync(Guid id)
    {
        var query = QueryAsync();
        // The call is left to finish: cancelling it would end the connection with it.
        return await Task.WhenAny(query, Task.Delay(IdleAnswerLimit)) == query ? await query : null;

        async Task<bool?> QueryAsync()
        {
            bool? idle = null;
            await commands.RunAsync(async token =>
            {
                if (host.Current is not { } source) return;
                try
                {
                    var answer = await source.ReadIdleAsync(id, token);
                    if (host.Current == source) idle = answer;
                }
                catch (Exception refusal) when (refusal is SessionProtocolException or InvalidDataException or
                    InvalidOperationException)
                {
                    UiFailureReporter.Record(refusal, "Idle state of a terminal");
                }
            });
            return idle;
        }
    }

    /// <summary>Null while the terminal runs, and when the host does not know how it ended or cannot be asked.</summary>
    internal async Task<SessionEnd?> ReadEndAsync(Guid id)
    {
        SessionEnd? end = null;
        await commands.RunAsync(async token =>
        {
            if (host.Current is not { } owner) return;
            var answer = await TerminalEndQuery.ReadAsync(owner, id, token);
            if (host.Current == owner) end = answer;
        });
        return end;
    }

    internal async Task<TerminalHistoryPage?> ReadHistoryAsync(long offset, int before)
    {
        var source = host.Current;
        var initial = state.Current;
        var stamp = activation();
        if (initial is null || source is null || lifetime.IsCancellationRequested) return null;
        bool Valid() => host.Current == source && activation() == stamp && state.Current?.Id == initial.Id &&
            state.Current.Epoch == initial.Epoch;
        TerminalHistoryPage? page = null;
        await commands.RunAsync(async ct =>
        {
            if (!Valid()) return;
            page = await source.ReadHistoryAsync(initial.Id, initial.Epoch, offset, before, ct);
            if (!Valid()) return;
            if (page.Evicted) report("History changed. Scroll to the bottom and try again.", NoticeSeverity.Warning);
        });
        return Valid() ? page : null;
    }

    /// <summary>Null when this terminal can no longer be asked.</summary>
    internal async Task<TerminalPrompts?> ReadPromptsAsync()
    {
        var source = host.Current;
        var initial = state.Current;
        var stamp = activation();
        if (initial is null || source is null || lifetime.IsCancellationRequested) return null;
        bool Valid() => host.Current == source && activation() == stamp && state.Current?.Id == initial.Id;
        TerminalPrompts? prompts = null;
        await commands.RunAsync(async ct =>
        {
            if (Valid()) prompts = await source.ReadPromptsAsync(initial.Id, ct);
        });
        return Valid() ? prompts : null;
    }
}
