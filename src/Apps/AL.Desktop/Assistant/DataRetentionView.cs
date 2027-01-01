using AL.Agents;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Read-only information about the saved policy, independent of edits to the project selection.</summary>
internal static class DataRetentionView
{
    internal static ScrollViewer Create(int savedDays)
    {
        var body = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 16, 8) };
        void Section(string title, string name, string text)
        {
            body.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
            body.Children.Add(new TextBlock { Name = name, Text = text, TextWrapping = TextWrapping.Wrap });
        }

        Section("Live terminals", "PrivacyLive",
            $"SessionHost keeps the screen and up to {TerminalHistoryPage.Capacity:N0} rows of scrollback in memory. " +
            "Closing the window can leave the terminal running. This history ends with the session.");
        Section("Saved terminal text", "PrivacyArchives",
            $"Only text you choose to archive is saved in Workspaces/Archives. Each copy holds up to " +
            $"{TerminalArchiveMaintenance.MaximumRows} rows or {TerminalArchiveStore.MaximumBytes / 1024} KiB, whichever comes first. " +
            $"Copies expire after {TerminalArchiveStore.DefaultDays * 24} hours. " +
            $"AL keeps up to {TerminalArchiveStore.DefaultCapacity} copies and removes the oldest first.");
        Section("Agent history", "PrivacyRuns",
            $"AL keeps up to {AgentRunStore.MaximumRuns} recent runs in Agents/runs for up to {AgentRunStore.MaximumAge.Days} days after activity. " +
            "Running agents are protected during cleanup. Deleting a run in AL does not delete the provider’s conversation.");
        Section("Project memory", "PrivacyActivity",
            $"Saved activity retention is {savedDays} days (default {AssistantOptions.Empty.Days}). " +
            "Decisions do not expire. Clearing or deleting a project deletes its activity and decisions. " +
            "Changing a trusted folder removes evidence from the previous source.");
        Section("Speech and sharing", "PrivacyVoice",
            "STT processes audio locally in memory. Recording and sending a question are separate choices. " +
            "With a provider selected, sending shares the question and approved evidence. " +
            "Check automatic submission after a pause on the voice tab. The provider sets its own retention policy.");
        Section("Local storage", "PrivacyStorage",
            @"AL keeps saved data under %LOCALAPPDATA%\AL for this Windows user. Project activity and decisions are in Memory\memory.db.");
        return new ScrollViewer { Content = body };
    }
}
