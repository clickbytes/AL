namespace AL.Desktop;

/// <summary>Lets the person choose one of several things to do, with a filter above the list.</summary>
internal interface IToolPicker
{
    /// <summary>Shows the choices and runs the chosen one.</summary>
    /// <param name="current">Whether the choices still fit what the window shows. Asked again before one runs.</param>
    /// <param name="initial">The filter that is typed at the start.</param>
    Task ShowAsync(string title, IReadOnlyList<ToolChoice> choices, Func<bool> current, string hint = "Filter…",
        string? initial = null);

    /// <summary>Shows a text that the person can read and copy.</summary>
    Task InspectAsync(string title, string text, Avalonia.Media.Color? color = null);
}
