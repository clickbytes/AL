using System.Globalization;
using AL.Memory;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>What the popup shows and asks of the state of the panel.</summary>
internal sealed record QuickAskState(bool Floating, bool Showing, bool Busy, bool Recording, bool HasProjects,
    bool EmptyDraft, IReadOnlyList<ActivityItem> Shown);

/// <summary>What only the popup has: its title row, the quick questions and the buttons below an answer.</summary>
internal sealed class QuickAskView
{
    private readonly Button firstSource, sources, startOver;

    internal DockPanel Header { get; } = new() { IsVisible = false };
    internal WrapPanel Prompts { get; } = new() { IsVisible = false };
    internal WrapPanel Sources { get; } = new() { IsVisible = false };

    /// <summary>What the buttons of the popup do.</summary>
    internal sealed record Commands(Func<Task> Close, Func<Task> Dock, Func<Task> Settings,
        Func<string, bool, Task> Ask, Func<Task> OpenFirst, Func<Task> StartOver);

    internal QuickAskView(AssistantLook look, Commands commands)
    {
        var close = look.Button("×", commands.Close, "QuickAskClose");
        AutomationProperties.SetName(close, "Close Ask AL");
        ToolTip.SetTip(close, "Close Ask AL · Esc");
        var dock = look.Button("Panel", commands.Dock, "QuickAskDock");
        ToolTip.SetTip(dock, "Move to the right dock");
        var configure = look.Button("Settings", commands.Settings, "QuickAskSettings");
        var heading = AssistantLook.Label("Ask AL", look.Accent);
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.FontWeight = FontWeight.SemiBold;
        heading.FontSize = 15;
        foreach (var control in new[] { close, dock, configure })
        {
            DockPanel.SetDock(control, Avalonia.Controls.Dock.Right);
            Header.Children.Add(control);
        }
        Header.Children.Add(heading);

        var polish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pl";
        Prompts.Children.Add(look.Button("What changed?", () => commands.Ask(polish
            ? "Co zmieniło się w wybranych projektach?" : "What changed in the selected projects?", false),
            "QuickAskChanges"));
        Prompts.Children.Add(look.Button("What's waiting?", () => commands.Ask(polish
            ? "Co czeka teraz na moją reakcję?" : "What needs my attention right now?", true), "QuickAskWaiting"));
        firstSource = look.Button("Open source", commands.OpenFirst, "QuickAskOpen");
        sources = look.Button("Sources", commands.Dock, "QuickAskSources");
        startOver = look.Button("New question", commands.StartOver, "QuickAskNew");
        Sources.Children.AddRange([firstSource, sources, startOver]);
    }

    internal void Sync(QuickAskState state)
    {
        Prompts.IsVisible = state.Floating && (!state.Showing || state.Shown.Count == 0) && !state.Busy &&
            !state.Recording && state.HasProjects && state.EmptyDraft;
        Sources.IsVisible = state.Floating && state.Showing && !state.Busy && !state.Recording;
        firstSource.IsVisible = sources.IsVisible = state.Shown.Count > 0;
        if (!Sources.IsVisible || !firstSource.IsVisible) return;
        sources.Content = $"Sources ({state.Shown.Count})";
        ToolTip.SetTip(firstSource, state.Shown[0].Title);
    }
}
