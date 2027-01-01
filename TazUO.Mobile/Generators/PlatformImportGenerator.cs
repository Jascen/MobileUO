using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Implements the partial methods of a [PlatformImport(ios, android)] class with a DllImport for each platform. The class has
/// a static OnAndroid that says which one to call. Nothing is looked up in a library before its first call.
/// </summary>
[Generator]
public sealed class PlatformImportGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<(string Name, string Text)> classes = context.SyntaxProvider.ForAttributeWithMetadataName(
            "ClassicUO.LegionScripting.CPython.PlatformImportAttribute",
            static (node, _) => node is ClassDeclarationSyntax,
            static (match, _) => (match.TargetSymbol.Name, Implement((ClassDeclarationSyntax)match.TargetNode, match.TargetSymbol, match.Attributes[0])));

        context.RegisterSourceOutput(classes, static (output, type) => output.AddSource(type.Name + ".PlatformImport.g.cs", type.Text));
    }

    private static string Implement(ClassDeclarationSyntax type, ISymbol symbol, AttributeData attribute)
    {
        MethodDeclarationSyntax[] methods = type.Members.OfType<MethodDeclarationSyntax>()
            .Where(m => m.Modifiers.Any(SyntaxKind.PartialKeyword)).ToArray();

        var text = new StringBuilder("using System;\nusing System.Runtime.InteropServices;\n");
        text.Append("namespace ").Append(symbol.ContainingNamespace.ToDisplayString()).Append(" {\n");
        text.Append("unsafe partial class ").Append(symbol.Name).Append(" {\n");

        foreach (MethodDeclarationSyntax method in methods)
        {
            string call = method.Identifier.Text + "(" + string.Join(", ", method.ParameterList.Parameters.Select(Pass)) + ")";
            string body = method.ReturnType.ToString() == "void"
                ? $"{{ if (OnAndroid) Android.{call}; else Ios.{call}; }}"
                : $"=> OnAndroid ? Android.{call} : Ios.{call};";
            text.Append($"{method.Modifiers} {method.ReturnType} {method.Identifier}{method.ParameterList} {body}\n");
        }

        Import(text, "Ios", (string)attribute.ConstructorArguments[0].Value!, methods);
        Import(text, "Android", (string)attribute.ConstructorArguments[1].Value!, methods);
        return text.Append("}\n}\n").ToString();
    }

    private static void Import(StringBuilder text, string platform, string library, MethodDeclarationSyntax[] methods)
    {
        text.Append("private static class ").Append(platform).Append(" {\n");

        foreach (MethodDeclarationSyntax method in methods)
            text.Append($"[DllImport({SymbolDisplay.FormatLiteral(library, true)})] public static extern {method.ReturnType} {method.Identifier}{method.ParameterList};\n");

        text.Append("}\n");
    }

    private static string Pass(ParameterSyntax parameter) => (parameter.Modifiers.ToString() + " " + parameter.Identifier.Text).Trim();
}
