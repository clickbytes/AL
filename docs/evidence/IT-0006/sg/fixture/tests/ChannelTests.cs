namespace Demo;

public static class ChannelTests
{
    public static bool RejectsOversize() => !Channel.Send(new string('x', 17));
}
