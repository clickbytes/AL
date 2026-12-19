using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;
bool passed = true;
foreach (bool split in new[] { false, true })
{
    using var grid = new Screen(20, 5);
    grid.Write("Ażółć"u8, split);
    Console.WriteLine($"split={split} text={grid.Line(0)} cursor={grid.X},{grid.Y}");
    passed &= grid.Line(0) == "Ażółć" && grid.X == 5 && grid.Y == 0;
}
using (var grid = new Screen(20, 5))
{
    grid.Write("\e[31mR\e[0mN"u8, true);
    Console.WriteLine($"text={grid.Line(0)} colors={grid.Foreground(0)},{grid.Foreground(1)}");
    passed &= grid.Line(0) == "RN" && grid.Foreground(0) == 1 && grid.Foreground(1) == -1;
}
using (var grid = new Screen(20, 5))
{
    grid.Write("MAIN\e[?1049h\e[HALT"u8, true);
    Console.WriteLine($"alternate={grid.Alternate} text={grid.Line(0)}");
    passed &= grid.Alternate && grid.Line(0) == "ALT";
    grid.Write("\e[?1049l"u8, false);
    Console.WriteLine($"alternate={grid.Alternate} text={grid.Line(0)}");
    passed &= !grid.Alternate && grid.Line(0) == "MAIN";
}
using (var grid = new Screen(20, 5))
{
    grid.Write("A"u8, false);
    grid.Resize(30, 8);
    grid.Write("\e[8;30HZ"u8, false);
    Console.WriteLine($"resize={grid.Columns}x{grid.Rows} corners={grid.Line(0)},{grid.Line(7).TrimStart()}");
    passed &= grid.Columns == 30 && grid.Rows == 8 && grid.Line(0) == "A" && grid.Line(7) == new string(' ', 29) + "Z";
}
foreach (string path in args)
{
    using var json = JsonDocument.Parse(File.ReadAllBytes(path));
    passed &= Recording.Check(json.RootElement, "PS", "Shell", 90, 24);
    passed &= Recording.Check(json.RootElement, "TUI", "Tui", 80, 25);
}
Console.WriteLine(passed ? "PASS" : "FAIL");
return passed ? 0 : 1;
