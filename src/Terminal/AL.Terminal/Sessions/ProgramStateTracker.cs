using AL.Session.Contracts;
using Devolutions.Terminal.Core;

namespace AL.Terminal;

/// <summary>Turns the reports of all programs of one terminal into the most urgent state. Titles and messages stay here.</summary>
internal sealed class ProgramStateTracker
{
    private const int AppLimit = 32;

    internal ProgramReport? Current { get; private set; }

    internal void Update(TerminalProgramStatusSnapshot snapshot)
    {
        TerminalProgramStatusRecord? urgent = null;
        foreach (var record in snapshot.Records.Values)
            if (urgent is null || Urgency(record.State) > Urgency(urgent.State) ||
                Urgency(record.State) == Urgency(urgent.State) && string.CompareOrdinal(record.Id, urgent.Id) < 0)
                urgent = record;
        if (urgent is null)
        {
            Current = null;
            return;
        }

        var state = State(urgent.State);
        var block = state == ProgramState.Blocked ? Block(urgent.Kind) : null;
        var app = AppName(snapshot.GetEffectiveApp(urgent.Id));
        var progress = urgent.Progress is >= 0 and <= 100 ? urgent.Progress : null;
        // Progress alone is not a change of state.
        var changed = Current is { } last && (last.State, last.Block, last.App) == (state, block, app)
            ? last.ChangedUtcTicks : DateTime.UtcNow.Ticks;
        Current = new(state, block, progress, app, changed);
    }

    private static int Urgency(TerminalProgramState state) => state switch
    {
        TerminalProgramState.Blocked => 4,
        TerminalProgramState.Error => 3,
        TerminalProgramState.Working => 2,
        TerminalProgramState.Done => 1,
        _ => 0
    };

    private static ProgramState State(TerminalProgramState state) => state switch
    {
        TerminalProgramState.Blocked => ProgramState.Blocked,
        TerminalProgramState.Error => ProgramState.Error,
        TerminalProgramState.Working => ProgramState.Working,
        TerminalProgramState.Done => ProgramState.Done,
        _ => ProgramState.Idle
    };

    private static ProgramBlock? Block(TerminalProgramBlockKind? kind) => kind switch
    {
        TerminalProgramBlockKind.Permission => ProgramBlock.Permission,
        TerminalProgramBlockKind.Question => ProgramBlock.Question,
        TerminalProgramBlockKind.Auth => ProgramBlock.Auth,
        _ => null
    };

    private static string? AppName(string? app) =>
        app is { Length: > 0 and <= AppLimit } && app.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
            ? app : null;
}
