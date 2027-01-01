namespace AL.Desktop;

/// <summary>A window that knows whether the person asked for fewer effects, for views that are not the window.</summary>
internal interface IEffectsWindow
{
    bool ReducedActivityEffects { get; }
}
