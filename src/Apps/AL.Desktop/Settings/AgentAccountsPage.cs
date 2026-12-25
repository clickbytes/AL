using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>The agent accounts. Its values are not settings of this file, so it has nothing to reset.</summary>
internal sealed class AgentAccountsPage : SettingsPage
{
    internal AgentAccountsView Accounts { get; }

    internal AgentAccountsPage(SettingsBrushes brushes) : base("agents", brushes, resettable: false)
    {
        Accounts = new AgentAccountsView(new AgentAccountsPresenter(AgentAccountStore.Default(),
                states: AgentSignInStates.Shared),
            brushes.Text, brushes.Muted, brushes.Accent, brushes.Border);
        AddSection(null, Accounts);
    }

    protected override Control? Field(string fieldId) => fieldId == "agents.accounts" ? Accounts.FirstAction : null;

    protected override void Render(SettingsPresentation state, bool changed) { }
}
