using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Desktop;

/// <summary>Microphone preferences. They have their own file, so saving them never touches project memory.</summary>
internal sealed record AssistantVoiceOptions
{
    public int HoldMs { get; init; } = 500;
    public bool ListenOnOpen { get; init; } = true;
    public bool Sounds { get; init; } = true;
    public int Volume { get; init; } = 25;
    public bool EndOnPause { get; init; } = true;
    public int PauseMs { get; init; } = 1500;
    public bool AutoSubmit { get; init; }
    public bool Warm { get; init; } = true;
    public VoiceDevice Device { get; init; } = VoiceDevice.Auto;
    public bool Fallback { get; init; } = true;
    public int IdleSeconds { get; init; } = 30;

    internal bool Valid => HoldMs is >= 300 and <= 1500 && Volume is >= 0 and <= 100 &&
        PauseMs is >= 800 and <= 3000 && (!AutoSubmit || EndOnPause) &&
        Enum.IsDefined(Device) && IdleSeconds is >= 15 and <= 600;

    private static string FileName => Path.Combine(AssistantOptions.Root, "voice.json");

    /// <summary>Start hands-free on a new installation. Never assume consent from unreadable settings.</summary>
    internal static AssistantVoiceOptions Load()
    {
        try
        {
            if (JsonSerializer.Deserialize(File.ReadAllBytes(FileName),
                AssistantVoiceJson.Default.AssistantVoiceOptions) is { Valid: true } saved) return saved;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new() { ListenOnOpen = false };
        }
        return new() { ListenOnOpen = false };
    }

    internal void Save()
    {
        Directory.CreateDirectory(AssistantOptions.Root);
        AtomicFile.Write(FileName, file =>
            JsonSerializer.Serialize(file, this, AssistantVoiceJson.Default.AssistantVoiceOptions));
    }
}

[JsonSerializable(typeof(AssistantVoiceOptions))]
internal sealed partial class AssistantVoiceJson : JsonSerializerContext;
