using AL.Contracts;
using AL.Runtime.Composition;
using AL.Runtime.Dispatch;
using AL.Runtime.Modules;

namespace AL.Runtime;

internal static class RuntimeFactory
{
    internal const string Grid = "al.grid", Display = "al.display";
    internal const int Capacity = 4;
    internal static ModuleHost Create() => new(
        new Registration(new(Display, "1.0.0", [Grid], ["grid.measured"], ["display.last"]),
            static () => new DisplayModule()),
        new Registration(new(Grid, "1.0.0", [], [], ["grid.measured"]),
            static () => new GridModule()));

    internal static LocalClient<CountCells,int> Bind(ModuleHost started) =>
        new(CreateMeasurement(started), Capacity);

    internal static Measurement CreateMeasurement(ModuleHost started)
    {
        var handler = started.Get<GridModule>(Grid);
        var subscriber = started.Get<DisplayModule>(Display);
        return new(handler, new LocalPublisher<GridMeasured>(subscriber));
    }
}
