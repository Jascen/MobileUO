using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>Implements [GeneratedRegex] partial methods with an ordinary Regex, created on first use.</summary>
[Generator]
public sealed class RegexGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<string> methods = context.SyntaxProvider.ForAttributeWithMetadataName(
            "System.Text.RegularExpressions.GeneratedRegexAttribute",
            static (node, _) => node is MethodDeclarationSyntax,
            static (match, _) => Implement((IMethodSymbol)match.TargetSymbol, match.Attributes[0]));

        context.RegisterSourceOutput(methods.Collect(), static (output, all) =>
            output.AddSource("GeneratedRegex.g.cs", string.Join("\n", all)));
    }

    private static string Implement(IMethodSymbol method, AttributeData attribute)
    {
        string pattern = SymbolDisplay.FormatLiteral((string)attribute.ConstructorArguments[0].Value!, true);
        int options = attribute.ConstructorArguments.Length > 1 ? (int)attribute.ConstructorArguments[1].Value! : 0;
        options &= ~8; // Compiled emits code at run time, which phones don't allow

        const string regex = "global::System.Text.RegularExpressions.Regex";
        var text = new StringBuilder();
        int depth = 0;

        if (!method.ContainingNamespace.IsGlobalNamespace)
        {
            text.Append("namespace ").Append(method.ContainingNamespace.ToDisplayString()).Append(" {\n");
            depth++;
        }

        var types = new System.Collections.Generic.Stack<INamedTypeSymbol>();
        for (INamedTypeSymbol? t = method.ContainingType; t != null; t = t.ContainingType)
            types.Push(t);

        foreach (INamedTypeSymbol type in types)
        {
            string kind = type.IsRecord ? (type.IsValueType ? "record struct" : "record") : type.IsValueType ? "struct" : "class";
            text.Append("partial ").Append(kind).Append(' ').Append(type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)).Append(" {\n");
            depth++;
        }

        string modifiers = SyntaxFacts.GetText(method.DeclaredAccessibility) + (method.IsStatic ? " static" : "");
        text.Append($"private static {regex} __{method.Name};\n");
        text.Append($"{modifiers} partial {regex} {method.Name}() => __{method.Name} ??= new {regex}({pattern}, (global::System.Text.RegularExpressions.RegexOptions){options});\n");
        text.Append(string.Concat(Enumerable.Repeat("}\n", depth)));
        return text.ToString();
    }
}
