using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Implements [FileEmbed("file")] methods. TazUO's own generator looks beside the project being built, which
/// here is TazUO.Mobile; this one looks beside the TazUO project each source file belongs to.
/// </summary>
[Generator]
public sealed class FileEmbedGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor NotFound = new DiagnosticDescriptor(
        "MUO001", "Embedded file not found", "Embedded file not found: '{0}'", "MobileUO", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var methods = context.SyntaxProvider.ForAttributeWithMetadataName(
            "FileEmbed.FileEmbedAttribute",
            static (node, _) => node is MethodDeclarationSyntax,
            static (match, _) => ((IMethodSymbol)match.TargetSymbol, (string)match.Attributes[0].ConstructorArguments[0].Value!, match.TargetNode.SyntaxTree.FilePath));

        context.RegisterSourceOutput(methods, static (output, item) => Emit(output, item.Item1, item.Item2, item.Item3));
    }

    private static void Emit(SourceProductionContext output, IMethodSymbol method, string file, string source)
    {
        string? folder = Path.GetDirectoryName(source);

        while (folder != null && Directory.GetFiles(folder, "*.csproj").Length == 0)
            folder = Path.GetDirectoryName(folder);

        string path = Path.Combine(folder ?? "", file);

        if (!File.Exists(path))
        {
            output.ReportDiagnostic(Diagnostic.Create(NotFound, method.Locations.FirstOrDefault(), path));
            return;
        }

        var text = new StringBuilder();
        text.Append("namespace ").Append(method.ContainingNamespace.ToDisplayString()).Append(" {\n");
        text.Append("partial class ").Append(method.ContainingType.Name).Append(" {\n");
        text.Append(SyntaxFacts.GetText(method.DeclaredAccessibility)).Append(" static partial global::System.ReadOnlySpan<byte> ").Append(method.Name).Append("() => ");

        // Unity can't run compiled Direct3D shaders; Effect uses the Unity shader instead
        if (path.EndsWith(".fxc", StringComparison.OrdinalIgnoreCase))
        {
            text.Append("default");
        }
        else
        {
            text.Append("new byte[] {");

            foreach (byte b in File.ReadAllBytes(path))
                text.Append(b).Append(',');

            text.Append('}');
        }

        text.Append(";\n}\n}\n");
        output.AddSource(method.ContainingType.Name + "." + method.Name + ".g.cs", text.ToString());
    }
}
