using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

/// <summary>What AL does when it starts, what a new terminal runs and how much it may use.</summary>
internal sealed class SessionsPage : SettingsPage
{
    private readonly StartupChoiceView startupChoice;
    private readonly CheckBox shellProfile;
    private readonly CustomShellFields customShell;
    private readonly StackPanel perUserGitBash = new() { Name = "PerUserGitBash", Spacing = 6, IsVisible = false };
    private string? perUserGitBashFile;
    private string customShellPath = "";
    private readonly SettingsTextField cpuLimit;
    private readonly TextBlock room;
    private readonly Button groupLimits;

    internal SettingsChoiceList ShellList { get; }
    internal SettingsChoiceList LimitGroupList { get; }
    internal bool GroupLimitsEnabled { set => groupLimits.IsEnabled = value; }

    internal event Action? EditGroupLimits;

    internal SessionsPage(SettingsBrushes brushes, Func<bool> reopensLastSession,
        Action<bool> saveReopensLastSession, Action<string> reportStartupFailure) : base("sessions", brushes)
    {
        startupChoice = new StartupChoiceView(brushes.Text, reopensLastSession, saveReopensLastSession,
            reportStartupFailure);
        AddSection("When AL starts", startupChoice);

        ShellList = new SettingsChoiceList("Default shell", "SettingsDefaultShell", brushes.Text, brushes.Muted,
            brushes.Border);
        shellProfile = Option("Load my shell startup files", "LoadShellProfile", "sessions.shellProfile");
        customShell = new CustomShellFields(brushes.Text, brushes.Muted, brushes.Border, brushes.Alert);
        customShell.Chosen += shell => Edit("sessions.customShell", shell);
        perUserGitBash.Children.Add(Label(
            "Git Bash is installed for your account only, so AL does not list it. You can add it as your custom shell.",
            brushes.Muted));
        var useGitBash = OutlineButton("Use as custom shell…", "SettingsUsePerUserGitBash", () =>
        {
            if (perUserGitBashFile is { } file) customShell.Choose(file);
        });
        useGitBash.HorizontalAlignment = HorizontalAlignment.Left;
        perUserGitBash.Children.Add(useGitBash);
        AddSection("New terminals", ShellList, shellProfile,
            Label("New shells run your own profile or startup scripts, so their prompt and behaviour can differ. WSL always runs its own. Shells with an agent account never do.", brushes.Muted),
            customShell, perUserGitBash);

        var cpuBox = new TextBox
        {
            Name = "DefaultTerminalCpuPercent", Width = 130, HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(cpuBox, "Processor limit for new shell terminals, percent of this computer");
        cpuLimit = new SettingsTextField(cpuBox, brushes.Alert);
        cpuLimit.Submitted += () =>
        {
            if (!CpuLimitText.TryRead(cpuLimit.Text, out var basisPoints))
            {
                cpuLimit.Refuse(CpuLimitText.Refusal);
                return;
            }
            cpuLimit.Accept();
            Edit("sessions.cpuLimit", basisPoints);
            cpuLimit.Revert();
        };
        room = Label("", brushes.Muted);
        room.Name = "SettingsCpuRoom";
        groupLimits = OutlineButton("Group limits…", "SettingsDomainLimits", () => EditGroupLimits?.Invoke());
        LimitGroupList = new SettingsChoiceList("Limit group for new terminals", "SettingsAdmissionDomain",
            brushes.Text, brushes.Muted, brushes.Border, groupLimits);
        AddSection("Limits",
            Label("Processor limit for new shell terminals (% of this computer)", brushes.Text), cpuLimit, room,
            LimitGroupList);
    }

    internal void ReloadStartupChoice() => startupChoice.Reload();

    internal void OfferPerUserGitBash(string? file)
    {
        perUserGitBashFile = file;
        ShowPerUserGitBash();
    }

    internal bool TryRevertText() => cpuLimit.TryRevert() || customShell.TryRevert();

    internal void SubmitPendingText()
    {
        cpuLimit.Submit();
        customShell.SubmitPending();
    }

    internal void RevertText()
    {
        cpuLimit.Revert();
        customShell.Revert();
    }

    protected override Control? Field(string fieldId) => fieldId switch
    {
        "sessions.startup" => startupChoice.Selected,
        "sessions.shell" => ShellList.Field,
        "sessions.shellProfile" => shellProfile,
        "sessions.customShell" => customShell.FirstField,
        "sessions.cpuLimit" => cpuLimit.Box,
        "sessions.domain" => LimitGroupList.Field,
        "sessions.groupLimits" => groupLimits,
        _ => null
    };

    protected override void Render(SettingsPresentation state, bool changed)
    {
        startupChoice.Reload();
        shellProfile.IsChecked = state.LoadShellProfile;
        if (!changed) return;
        cpuLimit.Show(CpuLimitText.Format(state.DefaultTerminalCpuBasisPoints));
        customShell.Show(state.CustomShellPath, state.CustomShellArguments);
        room.Text = LimitGroups.Explain(state.DefaultTerminalCpuBasisPoints, state.Domain);
        customShellPath = state.CustomShellPath;
        ShowPerUserGitBash();
    }

    // The hint has nothing to say once that file is the custom shell.
    private void ShowPerUserGitBash() => perUserGitBash.IsVisible = perUserGitBashFile is not null &&
        !string.Equals(perUserGitBashFile, customShellPath, StringComparison.OrdinalIgnoreCase);
}
