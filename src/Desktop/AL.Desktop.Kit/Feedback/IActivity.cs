namespace AL.Desktop;

/// <summary>Where a window shows that work is going on.</summary>
internal interface IActivity
{
    /// <summary>Shows the message until the result is disposed.</summary>
    IDisposable Begin(string message);
}
