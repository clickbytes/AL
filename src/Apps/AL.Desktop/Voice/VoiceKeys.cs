using System.Diagnostics;
using Avalonia.Input;

namespace AL.Desktop;

// Keep the stopping keystroke inside the voice overlay until key-up, even if the
// decoder finishes first. Releasing Ctrl or Shift first does not end a hold.
internal sealed class VoiceKeys(KeyChord? shortcut)
{
    private readonly HashSet<Key> down = [];
    private readonly Stopwatch held = new();

    internal bool IsDown => down.Count != 0;

    internal void StartHold()
    {
        if (shortcut is not { } chord) return;
        down.Add(chord.Key);
        held.Restart();
    }

    internal bool IsRepeat(KeyChord chord) => down.Contains(chord.Key);
    internal bool IsShortcut(KeyChord chord) => chord == shortcut;
    internal void Consume(KeyChord chord) => down.Add(chord.Key);

    internal bool Released(Key key)
    {
        var normalized = new KeyChord(key).Key;
        down.Remove(normalized);
        if (!held.IsRunning || normalized != shortcut?.Key) return false;
        var pushToTalk = held.ElapsedMilliseconds >= 400;
        held.Reset();
        return pushToTalk;
    }

    internal void Reset()
    {
        down.Clear();
        held.Reset();
    }
}
