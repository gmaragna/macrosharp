using System.Text.RegularExpressions;
using MacroSharp.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Compilation = MacroSharp.Compiler.Compilation;
using Diagnostic = MacroSharp.Compiler.Diagnostic;

namespace MacroSharp.Language;

public enum CompletionKind { Local, Member, Routine, Table, Macro, Keyword, Type }

public sealed record CompletionEntry(string Text, CompletionKind Kind, string Description);

public sealed record HoverInfo(string Text, string? File, int Line, int Col);

/// <summary>Analisi di un progetto Macro#: errori, completamento e definizioni.
/// Traduce i sorgenti in C# e interroga Roslyn, che conosce anche tutta la libreria .NET.</summary>
public sealed class LanguageService(string projectDir, string sdkDir)
{
    const string Marker = "MSCURSORE";
    const string ImplicitUsings = "global using System; global using System.IO; global using System.Linq; global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks; global using System.Collections.Generic;";
    static readonly CSharpParseOptions Parse = new(LanguageVersion.Latest);
    static readonly SymbolDisplayFormat Display = SymbolDisplayFormat.MinimallyQualifiedFormat;

    List<MetadataReference>? _refs;
    string? _refsStamp;

    string RefsFile => Path.Combine(projectDir, "obj", "macrosharp.refs");

    /// <summary>Riferimenti dell'ultima compilazione, NuGet compresi; prima della prima, quelli di base.</summary>
    List<MetadataReference> References()
    {
        lock (this)
        {
            var listed = File.Exists(RefsFile) ? File.ReadAllLines(RefsFile).Where(File.Exists).ToList() : [];
            // Conta anche la data delle DLL: una libreria ricompilata può avere metodi nuovi.
            var stamp = string.Join('|', listed.Select(p => $"{p}:{File.GetLastWriteTimeUtc(p).Ticks}"));
            if (_refs != null && stamp == _refsStamp) return _refs;
            _refsStamp = stamp;
            var paths = listed.Count > 0
                ? listed
                : Directory.GetFiles(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "*.dll")
                    .Where(p => Path.GetFileName(p) is var n && (n.StartsWith("System.") || n is "mscorlib.dll" or "netstandard.dll" or "Microsoft.CSharp.dll") && !n.Contains(".Native"))
                    .Concat(Directory.Exists(Path.Combine(sdkDir, "runtime")) ? Directory.GetFiles(Path.Combine(sdkDir, "runtime"), "*.dll").Where(p => !Path.GetFileName(p).StartsWith("e_sqlite3")) : []);
            return _refs = paths.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
        }
    }

    /// <summary>Sorgenti del progetto; il testo aperto nell'editor prevale su quello del disco.</summary>
    List<(string Path, string Text)> Sources(IReadOnlyDictionary<string, string> open) =>
        Files("*.mcs").Select(f => (f, open.TryGetValue(f, out var t) ? t : File.ReadAllText(f))).ToList();

    IEnumerable<string> Files(string pattern) =>
        Directory.EnumerateFiles(projectDir, pattern, SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(Path.GetRelativePath(projectDir, f), @"^(bin|obj)[\\/]", RegexOptions.IgnoreCase));

    CSharpCompilation Compile(string code) =>
        CSharpCompilation.Create("analisi",
            Files("*.cs").Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), Parse, f))
                .Prepend(CSharpSyntaxTree.ParseText(ImplicitUsings, Parse))
                .Prepend(CSharpSyntaxTree.ParseText(code, Parse, "MacroSharp.g.cs")),
            References(), new CSharpCompilationOptions(OutputKind.ConsoleApplication));

    public List<Diagnostic> Analyze(IReadOnlyDictionary<string, string> open)
    {
        var r = Compilation.Compile(Sources(open));
        if (r.Diagnostics.Count > 0) return r.Diagnostics;
        return Compile(r.Code).GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error && d.Location.IsInSource)
            .Select(d => (d, Span: d.Location.GetMappedLineSpan()))
            .Select(x => new Diagnostic(x.Span.Path, x.Span.StartLinePosition.Line + 1, 0, x.d.Id, x.d.GetMessage()))
            .DistinctBy(d => (d.File, d.Line, d.Code)).ToList();
    }

    public List<CompletionEntry> Complete(IReadOnlyDictionary<string, string> open, string file, int offset)
    {
        var text = open[file];
        int start = offset;
        while (start > 0 && IsWord(text[start - 1])) start--;
        int end = offset;
        while (end < text.Length && IsWord(text[end])) end++;
        if (InTextOrComment(text, start)) return [];

        int p = start;
        while (p > 0 && text[p - 1] is ' ' or '\t') p--;
        bool member = p > 0 && text[p - 1] == '.' && !(p > 1 && text[p - 2] == '.');
        var prevWord = Regex.Match(text[..p], @"[A-Za-z_]\w*$").Value;
        if (!member && start != p && prevWord == Kw.Use) return Macros(open);
        if (p > 0 && text[p - 1] == ':') return [.. Types(), .. Tables(open)];
        // Dopo 'x: ' dentro una dichiarazione e dopo i nomi nuovi non c'è nulla da proporre.
        if (!member && start != p && prevWord is var w && new[] { Kw.Var, Kw.Table, Kw.Proc, Kw.Func, Kw.Macro, Kw.Key }.Contains(w)) return [];

        var symbols = Symbols(open, file, text, start, end, member);
        if (member) return symbols;
        return Keywords().Concat(symbols).Concat(Tables(open)).Concat(Types()).DistinctBy(c => c.Text).ToList();
    }

    static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>Mette un segnaposto nel punto del cursore e chiede a Roslyn cosa è visibile lì.
    /// Mentre si scrive il codice è incompleto: si provano le chiusure più comuni.</summary>
    List<CompletionEntry> Symbols(IReadOnlyDictionary<string, string> open, string file, string text, int start, int end, bool member)
    {
        // Parentesi già chiuse dopo il cursore, come in 'if (c.|)': anche la chiusura va provata dopo di esse.
        int close = end + Regex.Match(text[end..], @"^(\s*\))*").Length;
        foreach (var (at, tail) in new[] { (end, ""), (end, ";"), (end, " { }"), (close, " { }"), (close, ";"), (end, "); }"), (end, ") { }"), (end, ");"), (end, " = 0;") })
        {
            var map = new Dictionary<string, string>(open) { [file] = text[..start] + Marker + text[end..at] + tail + text[at..] };
            var r = Compilation.Compile(Sources(map));
            if (r.Diagnostics.Count > 0) continue;
            var comp = Compile(r.Code);
            var tree = comp.SyntaxTrees[0];
            var node = tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>().FirstOrDefault(n => n.Identifier.Text == Marker);
            if (node == null) continue;
            var model = comp.GetSemanticModel(tree);
            if (!member) return Describe(model.LookupSymbols(node.SpanStart)).ToList();

            var target = node.Parent switch
            {
                MemberAccessExpressionSyntax m => m.Expression,
                MemberBindingExpressionSyntax b => b.Ancestors().OfType<ConditionalAccessExpressionSyntax>().First().Expression,
                QualifiedNameSyntax q => q.Left,
                _ => null
            };
            if (target == null) continue;
            var symbol = model.GetSymbolInfo(target).Symbol;
            var type = model.GetTypeInfo(target).Type;
            // 'Cliente.Nome' in Ordine può indicare sia il campo sia la tabella: il tipo dell'espressione decide.
            bool isStatic = symbol is INamespaceOrTypeSymbol;
            INamespaceOrTypeSymbol? container = isStatic ? (INamespaceOrTypeSymbol)symbol! : type;
            if (container == null || container is IErrorTypeSymbol) continue;
            if (node.Parent is MemberBindingExpressionSyntax && container is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nt) container = nt.TypeArguments[0];
            return Describe(model.LookupSymbols(node.SpanStart, container, includeReducedExtensionMethods: true)
                .Where(s => isStatic ? s.IsStatic || s is INamespaceOrTypeSymbol : !s.IsStatic && s is not ITypeSymbol)).ToList();
        }
        return [];
    }

    static IEnumerable<CompletionEntry> Describe(IEnumerable<ISymbol> symbols) =>
        symbols.Where(s => s.CanBeReferencedByName && s.Name != Marker && !IsInternal(s))
            .GroupBy(s => s.Name).OrderBy(g => g.Key)
            .Select(g =>
            {
                var s = g.First();
                var kind = s switch
                {
                    ILocalSymbol or IParameterSymbol or IRangeVariableSymbol => CompletionKind.Local,
                    IMethodSymbol { ContainingType.Name: "MsModuli" or "MsFunzioni" } => CompletionKind.Routine,
                    INamedTypeSymbol t => t.AllInterfaces.Any(i => i.Name == "IMsRecord") ? CompletionKind.Table : CompletionKind.Type,
                    INamespaceSymbol => CompletionKind.Type,
                    _ => CompletionKind.Member
                };
                return new CompletionEntry(s.Name, kind, Text(s) + (g.Count() > 1 ? $"\n(+{g.Count() - 1} varianti)" : ""));
            });

    static bool IsInternal(ISymbol s) =>
        s.Name is "MsModuli" or "MsDati" or "MsProgram" or "MsMain" or "MsFunzioni" || Regex.IsMatch(s.Name, @"^(ms_|Ms(Ins|Upd|Del|Check)\d*$)") || s is INamedTypeSymbol { ContainingNamespace.Name: "Runtime" } && s.ToDisplayString().StartsWith("MacroSharp.");

    /// <summary>Firma con i nomi dei tipi di Macro#.</summary>
    static string Text(ISymbol s) =>
        s switch { ILocalSymbol l => $"{l.Name}: {Name(l.Type)}", IParameterSymbol p => $"{p.Name}: {Name(p.Type)}", IPropertySymbol { IsIndexer: false } p => $"{p.ContainingType.Name}.{p.Name}: {Name(p.Type)}", _ => Rename(s.ToDisplayString(Display)) };

    static string Name(ITypeSymbol t) => Rename(t.ToDisplayString(Display));

    static string Rename(string s) => Regex.Replace(s, @"\b(decimal|string|double|DateTime|DateOnly)\b", m => m.Value switch { "decimal" => "dec", "string" => "text", "double" => "dbl", "DateTime" => "dt", _ => "date" });

    public static List<CompletionEntry> Keywords() =>
        Kw.All.Select(k => new CompletionEntry(k, CompletionKind.Keyword, Help.Find(k) is { } h ? Describe(h) : "")).ToList();

    public static string Describe(HelpTopic h) => $"{h.Title}\n{h.Text}\n\nSintassi: {h.Syntax}\n\nF1 per gli esempi";

    static IEnumerable<CompletionEntry> Types() => Kw.Types.Keys.Select(t => new CompletionEntry(t, CompletionKind.Type, "Tipo Macro#"));

    List<CompletionEntry> Declared(IReadOnlyDictionary<string, string> open, string pattern, CompletionKind kind) =>
        Sources(open).SelectMany(s => Regex.Matches(s.Text, pattern, RegexOptions.Multiline)).Select(m => new CompletionEntry(m.Groups[1].Value, kind, m.Value.Trim())).DistinctBy(c => c.Text).ToList();

    List<CompletionEntry> Tables(IReadOnlyDictionary<string, string> open) => Declared(open, $@"^\s*{Kw.Table}\s+(\w+)", CompletionKind.Table);

    List<CompletionEntry> Macros(IReadOnlyDictionary<string, string> open) => Declared(open, $@"^\s*{Kw.Macro}\s+(\w+)\s*\([^)]*\)", CompletionKind.Macro);

    /// <summary>Descrizione e posizione della definizione del nome sotto il cursore.</summary>
    public HoverInfo? Info(IReadOnlyDictionary<string, string> open, string file, int offset)
    {
        var text = open[file];
        int s = Math.Min(offset, text.Length), e = s;
        while (s > 0 && IsWord(text[s - 1])) s--;
        while (e < text.Length && IsWord(text[e])) e++;
        if (s == e || InTextOrComment(text, s) && !InHole(text, s)) return null;
        var word = text[s..e];
        bool member = s > 0 && text[s - 1] == '.';
        if (!member && Kw.All.Contains(word) && Help.Find(word) is { } h) return new(Describe(h), null, 0, 0);
        foreach (var src in Sources(open))
            if (Regex.Match(src.Text, $@"^\s*{Kw.Macro}\s+({word})\s*\([^)]*\)", RegexOptions.Multiline) is { Success: true } m)
                return new(m.Value.Trim(), src.Path, src.Text[..m.Groups[1].Index].Count(c => c == '\n') + 1, 1);

        var r = Compilation.Compile(Sources(open));
        if (r.Diagnostics.Count > 0) return null;
        var comp = Compile(r.Code);
        var tree = comp.SyntaxTrees[0];
        var model = comp.GetSemanticModel(tree);
        int line = text[..s].Count(c => c == '\n');
        int lineStart = text.LastIndexOf('\n', Math.Max(0, s - 1)) + 1;
        // Lo stesso nome può comparire più volte sulla riga: conta la posizione tra le occorrenze.
        int nth = s > lineStart ? Regex.Matches(text[lineStart..s], $@"\b{word}\b").Count : 0;
        var found = tree.GetRoot().DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken) && t.Text == word)
            .Where(t => t.GetLocation().GetMappedLineSpan() is var sp && sp.StartLinePosition.Line == line && string.Equals(sp.Path, file, StringComparison.OrdinalIgnoreCase))
            .Select(t => model.GetSymbolInfo(t.Parent!).Symbol ?? model.GetDeclaredSymbol(t.Parent!)).OfType<ISymbol>().ToList();
        var symbol = found.ElementAtOrDefault(nth) ?? found.FirstOrDefault();
        if (symbol == null) return null;
        var loc = symbol.Locations.FirstOrDefault(l => l.IsInSource)?.GetMappedLineSpan();
        return new(Text(symbol), loc is { HasMappedPath: true } ? loc.Value.Path : null, (loc?.StartLinePosition.Line ?? 0) + 1, 1);
    }

    static bool InHole(string text, int offset)
    {
        int ls = offset == 0 ? 0 : text.LastIndexOf('\n', offset - 1) + 1, open = text.LastIndexOf('{', Math.Max(0, offset - 1));
        return open >= ls && text.IndexOf('}', open) >= offset;
    }

    public static bool InTextOrComment(string text, int offset)
    {
        for (int i = 0; i < offset; i++)
        {
            char c = text[i], n = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '/' && n is '/' or '*' && c == '/')
            {
                int e = n == '/' ? text.IndexOf('\n', i) : text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (e < 0 || e >= offset) return true;
                i = n == '/' ? e : e + 1;
            }
            else if (c == '"')
            {
                for (i++; i < text.Length && text[i] != '"' && text[i] != '\n'; i++) if (text[i] == '\\') i++;
                if (i >= offset) return true;
            }
        }
        return false;
    }
}
