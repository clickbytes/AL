using System.Diagnostics;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using AL.BindingProbe;

var timer = Stopwatch.StartNew();
var trees = args.Skip(1).Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path),
    new CSharpParseOptions(LanguageVersion.CSharp14), path: path)).ToArray();
var refs = Directory.EnumerateFiles(args[0], "*.dll")
    .Select(path => MetadataReference.CreateFromFile(path));
var compilation = CSharpCompilation.Create("CG06", trees, refs,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
        nullableContextOptions: NullableContextOptions.Enable));
var diagnostics = compilation.GetDiagnostics()
    .Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning).ToArray();
if (diagnostics.Length > 0) throw new InvalidDataException(string.Join("\n", diagnostics.Select(d => d.ToString())));
var calls = trees.SelectMany(tree => Calls.Read(compilation.GetSemanticModel(tree))).ToList();
var pairs = calls.Where(c => c.target != null).Select(c => (c.caller, c.target)).Distinct()
    .Select(pair => new[] { pair.caller, pair.target });
Console.WriteLine(JsonSerializer.Serialize(new
{
    roslyn = typeof(CSharpCompilation).Assembly.GetName().Version,
    runtime = Environment.Version, diagnostics = diagnostics.Length, calls, pairs
}));
using var process = Process.GetCurrentProcess();
Console.Error.WriteLine(JsonSerializer.Serialize(new
{
    workMs = timer.Elapsed.TotalMilliseconds,
    cpuMs = process.TotalProcessorTime.TotalMilliseconds,
    peakBytes = process.PeakWorkingSet64
}));
