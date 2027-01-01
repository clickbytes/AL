using AL.Desktop;

internal static class AssistantEndpointChecks
{
    internal static void Run()
    {
        var idle = new AssistantEndpoint(1500);
        Continue(idle, 0, 60);
        Continue(idle, 97, 2);
        Continue(idle, 0, 40);
        Check(!idle.HeardSpeech, "initial silence and short noise");

        foreach (var startup in new[] { 0, 1, 3 })
        for (var background = 0; background <= 40; background++)
        {
            var input = new AssistantEndpoint(1500);
            Continue(input, 0, startup);
            for (var i = 0; i < 30; i++) Continue(input, background + i % 3, 1);
            Check(!input.HeardSpeech, "microphone unmuting onto room noise");
            foreach (var level in new[] { 64, 61, 72, 58 }) Continue(input, level, 1);
            for (var i = 1; i <= 18; i++) Continue(input, background + i % 3, 1);
            Check(input.Push(background + 1), "return to room noise after speech");
        }

        var room = new AssistantEndpoint(1500);
        for (var i = 0; i < 50; i++) Continue(room, 20 + i % 4, 1);
        Check(!room.HeardSpeech, "steady background");
        Continue(room, 54, 3);
        Check(room.HeardSpeech, "voice above background");
        Continue(room, 21, 17);
        Continue(room, 40, 4);
        Continue(room, 22, 18);
        Continue(room, 100, 1);
        Continue(room, -1, 25);
        Continue(room, 101, 25);
        Check(room.Push(22), "resumed speech, isolated click and missing readings");
        room.ObserveTranscript();
        Continue(room, 0, 40);
        Continue(room, 72, 4);
        Continue(room, 0, 40);

        var soft = new AssistantEndpoint(800);
        Continue(soft, 0, 20);
        Continue(soft, 14, 2);
        soft.ObserveTranscript();
        Continue(soft, 0, 9);
        soft.ObserveTranscript();
        Check(soft.HeardSpeech && soft.Push(0), "repeated preview does not extend silence");

        foreach (var (milliseconds, frames) in new[] { (800, 10), (1500, 19), (3000, 38) })
        {
            var voice = new AssistantEndpoint(milliseconds);
            Continue(voice, 58, 4);
            Check(voice.HeardSpeech, "immediate speech");
            Continue(voice, 0, frames - 1);
            Check(voice.Push(0), $"pause rounded up to {frames} complete frames");
        }
        Console.WriteLine("PASS hands-free speech onset, background, pauses and repeated previews");
    }

    private static void Continue(AssistantEndpoint endpoint, int level, int frames)
    {
        for (var i = 0; i < frames; i++)
            Check(!endpoint.Push(level), "unexpected end of question");
    }

    private static void Check(bool success, string scenario)
    {
        if (!success) throw new InvalidOperationException("Assistant voice endpoint: " + scenario);
    }
}
