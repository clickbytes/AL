global using System;
global using System.Threading;
global using System.Threading.Tasks;

namespace BindingFixture;

internal static class Operations
{
    public static int Twice(int x) => 2 * x;
    public static int Encode(int x) => x;
    public static int Encode(string x) => x.Length;
    public static int Read() => 1;
}

internal static class Other
{
    public static int Read() => 2;
    public static int Abs(int x) => x;
}

internal static class Routes
{
    public static int Direct() => Operations.Twice(3);
    public static int Number() => Operations.Encode(3);
    public static int Text() => Operations.Encode("abc");
    public static int First() => Operations.Read();
    public static int Second() => Other.Read();
    public static int External() => Math.Abs(-3);
}
