namespace Demo;

public static class Channel
{
    public static bool Send(string frame) => frame.Length <= 16;
}
