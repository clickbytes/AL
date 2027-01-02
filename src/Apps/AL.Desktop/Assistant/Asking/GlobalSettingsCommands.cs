namespace AL.Desktop;

/// <summary>Local changes from the person's own Global draft. Provider responses never enter this path.</summary>
internal sealed class GlobalSettingsCommands(AssistantService service, AssistantSources sources, AskPrompt prompt,
    Func<bool> current)
{
    internal const string Help = "Global · Review each question before sending. Local commands · /sounds on|off · /volume 0–100 · /stt auto|cpu|gpu";
    private bool pending;

    internal async Task<bool> TryRunAsync(string text, bool speech)
    {
        if (pending) return true;
        var before = service.Voice;
        var change = Parse(text, before);
        if (change is null && !Reserved(text)) return false;
        if (!prompt.Global)
        {
            prompt.ShowResult("Switch to Global to change AL settings. Nothing sent.");
            return true;
        }
        if (!speech || change is null)
        {
            prompt.ShowResult(!speech ? "STT is disabled. Nothing changed." : "Unknown command or invalid value. " + Help);
            return true;
        }
        var (after, summary) = change.Value;
        if (before == after)
        {
            prompt.ShowResult("This setting is already active.");
            return true;
        }
        pending = true;
        var revision = service.Revision;
        bool SameDraft() => current() && revision == service.Revision && prompt.Question.Text?.Trim() == text;
        try
        {
            var allowed = await sources.ReviewAssistantTextAsync("Change AL settings?",
                summary + "\n\nApplies to all AL windows. Nothing is sent to a provider.", "Apply");
            if (!SameDraft()) return true;
            if (!allowed) prompt.ShowResult("Nothing changed.");
            else
            {
                var saved = await service.SaveVoiceAsync(after, before);
                if (!SameDraft()) return true;
                if (saved) prompt.Clear(text);
                prompt.ShowResult(saved ? "Saved · " + summary : "Settings changed in another window. Try again.");
            }
            prompt.Question.Focus();
        }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            if (SameDraft()) prompt.ShowResult("Could not save this setting. Check STT settings.");
        }
        finally { pending = false; }
        return true;
    }

    private static bool Reserved(string text) => text.StartsWith('/') &&
        text.Split(' ', 2)[0].ToLowerInvariant() is "/sounds" or "/volume" or "/stt";

    internal static (AssistantVoiceOptions Options, string Summary)? Parse(string text, AssistantVoiceOptions before)
    {
        var words = text.Trim().TrimEnd('.', '!', '?').ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words switch
        {
            ["/sounds", "on"] or ["włącz", "dźwięki"] or ["turn", "on", "sounds"] =>
                (before with { Sounds = true }, "Turn on Ask AL sounds"),
            ["/sounds", "off"] or ["wyłącz", "dźwięki"] or ["turn", "off", "sounds"] =>
                (before with { Sounds = false }, "Turn off Ask AL sounds"),
            ["/volume", _] or ["ustaw", "głośność", "na", _] or ["set", "volume", "to", _]
                when int.TryParse(words[^1].TrimEnd('%'), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var volume) && volume is >= 0 and <= 100 =>
                (before with { Volume = volume }, $"Ask AL sound volume · {before.Volume}% → {volume}%"),
            ["/stt", _] or ["ustaw", "stt", "na", _] or ["set", "stt", "to", _]
                when words[^1] is "auto" or "cpu" or "gpu" =>
                Device(before, words[^1] switch { "cpu" => VoiceDevice.CPU, "gpu" => VoiceDevice.GPU, _ => VoiceDevice.Auto }),
            _ => null
        };
    }

    private static (AssistantVoiceOptions, string) Device(AssistantVoiceOptions before, VoiceDevice device) =>
        (before with { Device = device }, $"STT device · {before.Device} → {device}");
}
