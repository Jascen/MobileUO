// MobileUO: C# scripts compile code at run time, which phones don't allow. These stand in for the compiler
// library so the rest of TazUO's scripting builds unchanged. Running a C# script reports the message below.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.Scripting;

namespace Microsoft.CodeAnalysis
{
    public enum DiagnosticSeverity
    {
        Hidden,
        Info,
        Warning,
        Error
    }

    public struct LinePosition
    {
        public int Line { get; set; }
    }

    public struct FileLinePositionSpan
    {
        public LinePosition StartLinePosition { get; set; }
    }

    public sealed class Location
    {
        public FileLinePositionSpan GetLineSpan() => default;
    }

    public sealed class Diagnostic
    {
        public DiagnosticSeverity Severity { get; set; }
        public Location Location { get; } = new Location();
        public string GetMessage() => string.Empty;
    }
}

namespace Microsoft.CodeAnalysis.Scripting
{
    public sealed class CompilationErrorException : Exception
    {
        public CompilationErrorException(string message) : base(message) { }
        public IReadOnlyList<Diagnostic> Diagnostics { get; } = Array.Empty<Diagnostic>();
    }

    public sealed class ScriptOptions
    {
        public static ScriptOptions Default { get; } = new ScriptOptions();
        public ScriptOptions WithReferences(params Assembly[] references) => this;
        public ScriptOptions WithImports(params string[] imports) => this;
        public ScriptOptions WithEmitDebugInformation(bool emit) => this;
        public ScriptOptions WithFileEncoding(Encoding encoding) => this;
        public ScriptOptions WithFilePath(string path) => this;
    }

    public sealed class ScriptState<T>
    {
        public T ReturnValue => default;
    }

    public sealed class Script<T>
    {
        internal const string Message = "C# scripts can't run on phones or tablets. Python scripts are the alternative.";
        public void Compile() => throw new CompilationErrorException(Message);
        public Task<ScriptState<T>> RunAsync(object globals, CancellationToken token) => throw new CompilationErrorException(Message);
    }
}

namespace Microsoft.CodeAnalysis.CSharp.Scripting
{
    public static class CSharpScript
    {
        public static Script<T> Create<T>(string code, ScriptOptions options, Type globalsType) => new Script<T>();
    }
}

namespace ClassicUO.LegionScripting.Analysis.CSharp
{
    /// <summary>Finds no editable constants, since C# scripts can't run here anyway.</summary>
    public sealed class CSharpScriptAnalyzer : ScriptAnalyzer
    {
        public CSharpScriptAnalyzer(string[] lines) : base(lines) { }
        public override ScriptConstantSymbol[] GetConstants(ScriptConstantScopes scopes) => Array.Empty<ScriptConstantSymbol>();
        public override ScriptValueProblem ValidateValue(ScriptConstantSymbol constant, string editedText) => ScriptValueProblem.None;
    }
}
