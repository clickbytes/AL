using System.Reflection;
using Avalonia.Controls;
using Avalonia.Threading;

/// <summary>Changes the scaling of a headless window as moving it to another monitor would.</summary>
internal static class HeadlessScaling
{
    internal static void SetScaling(Window target, double scale)
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var impl = target.PlatformImpl!;
        impl.GetType().GetField("<RenderScaling>k__BackingField", members)!.SetValue(impl, scale);
        ((Action<double>?)impl.GetType().GetProperty("ScalingChanged", members)!.GetValue(impl))?.Invoke(scale);
        Dispatcher.UIThread.RunJobs();
    }
}
