using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>A part of the session details with its own heading. It follows the selected session.</summary>
internal interface ISessionSection
{
    Control View { get; }

    /// <summary>Shows the selected session, or nothing for null.</summary>
    void Show(SessionDetail? session);
}
