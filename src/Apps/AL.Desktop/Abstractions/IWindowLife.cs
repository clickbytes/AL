namespace AL.Desktop;

/// <summary>Whether a window still accepts work.</summary>
internal interface IWindowLife
{
    /// <summary>True from the moment that the window begins to close. Nothing is shown in it from then on.</summary>
    bool Ending { get; }
}
