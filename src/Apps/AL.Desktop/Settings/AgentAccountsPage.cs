using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>The agent accounts. Its values are not settings of this file, so it has nothing to reset.</summary>
internal sealed class AgentAccountsPage : SettingsPage
{
    internal AgentAccountsView Accounts { get; }
    internal Func<Task>? ConfigureAssistant { get; set; }

    internal AgentAccountsPage(SettingsBrushes brushes, AgentSignInStates signIns)
        : base("agents", brushes, resettable: false)
    {
        Accounts = new AgentAccountsView(new AgentAccountsPresenter(AgentAccountStore.Default(),
                states: signIns),
            brushes.Text, brushes.Muted, brushes.Accent, brushes.Border);
        var assistant = WorkspaceButtonStyle.CreateAction("AL Assistant settings…", WorkspaceButtonVariant.Secondary);
        assistant.Name = "AssistantSettings";
        assistant.Click += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is not null && ConfigureAssistant is { } configure)
                _ = UiCommand.RunAsync(configure, "AL Assistant");
        };
        AddSection(null, Accounts);
        AddSection("AL Assistant", assistant);
    }

    protected override Control? Field(string fieldId) => fieldId == "agents.accounts" ? Accounts.FirstAction : null;

    protected override void Render(SettingsPresentation state, bool changed) { }
}
