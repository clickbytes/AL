namespace AL.Desktop;

/// <summary>Keeps the saved layout of a window up to date.</summary>
internal interface ILayoutSaver
{
    /// <summary>Says that something changed which the saved layout holds. It is written a moment later.</summary>
    void Changed();
}
