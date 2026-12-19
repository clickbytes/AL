// Run from the repository root with .NET 10 after building Desktop Release.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var source = "src/AL.Desktop";
var bin = Path.Combine(source, "bin/Release/net10.0-windows/win-x64");
var global = Path.Combine(source, "obj/Release/net10.0-windows/win-x64/AL.Desktop.GlobalUsings.g.cs");
var paths = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
    .Where(p => !p.Split(Path.DirectorySeparatorChar, '/').Any(part => part is "bin" or "obj"))
    .Append(global);
var trees = paths.Select(p => CSharpSyntaxTree.ParseText(File.ReadAllText(p), path: p)).ToArray();
var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
var references = runtime.Concat(Directory.GetFiles(bin, "*.dll").Where(p =>
    Path.GetFileName(p) != "AL.Desktop.dll" && !Path.GetFileName(p).StartsWith("av_") && !Path.GetFileName(p).StartsWith("lib") && !Path.GetFileName(p).StartsWith("e_sqlite")))
    .DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
    .Select(p => MetadataReference.CreateFromFile(p));
var compilation = CSharpCompilation.Create("AL.Desktop", trees, references,
    new CSharpCompilationOptions(OutputKind.WindowsApplication, allowUnsafe: true));
var target = compilation.GetTypeByMetadataName("AL.Desktop.TerminalWindow")!;
var parts = target.DeclaringSyntaxReferences.Select(s => s.SyntaxTree).Distinct().ToArray();
string FileName(SyntaxTree tree) => Path.GetFileName(tree.FilePath);
var edges = new SortedSet<string>(StringComparer.Ordinal);
var errors = 0;
foreach (var tree in parts)
{
    var model = compilation.GetSemanticModel(tree);
    foreach (var error in model.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
    {
        Console.Error.WriteLine(error);
        errors++;
    }
    foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
    {
        var symbol = model.GetSymbolInfo(name).Symbol;
        if (symbol is not (IMethodSymbol or IFieldSymbol or IPropertySymbol or IEventSymbol) ||
            !SymbolEqualityComparer.Default.Equals(symbol.ContainingType, target)) continue;
        var definition = symbol.DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree;
        if (definition == null || definition == tree) continue;
        edges.Add($"{FileName(tree)},{FileName(definition)},{symbol.Kind},{symbol.Name}");
    }
}
if (errors > 0) throw new InvalidOperationException($"{errors} errors in window sources");
Console.WriteLine("caller,owner,kind,member");
foreach (var edge in edges) Console.WriteLine(edge);
