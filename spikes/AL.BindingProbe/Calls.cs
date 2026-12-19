using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AL.BindingProbe;

internal sealed record Call(string caller, int line, string method, string? target);

internal static class Calls
{
    private static string Key(Location location) =>
        $"{Path.GetFileName(location.SourceTree!.FilePath)}:{location.GetLineSpan().StartLinePosition.Line + 1}";

    public static IEnumerable<Call> Read(SemanticModel model)
    {
        var root = model.SyntaxTree.GetRoot();
        foreach (var declaration in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        foreach (var invocation in declaration.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol symbol)
                throw new InvalidDataException($"Unresolved invocation at {invocation.GetLocation()}");
            var definition = (symbol.ReducedFrom ?? symbol).OriginalDefinition;
            var location = definition.Locations.SingleOrDefault(loc => loc.IsInSource);
            yield return new Call(Key(declaration.Identifier.GetLocation()),
                invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                symbol.ToDisplayString(), location == null ? null : Key(location));
        }
    }
}
