namespace MacroSharp.Compiler;

public sealed record CompileResult(string Code, List<Diagnostic> Diagnostics);

public static class Compilation
{
    public static CompileResult Compile(IEnumerable<(string Path, string Text)> sources)
    {
        var diags = new List<Diagnostic>();
        void Guard(Action a) { try { a(); } catch (CompileException e) { diags.Add(e.Diagnostic); } }

        var macros = new MacroExpander();
        var files = new List<List<Token>>();
        foreach (var (path, text) in sources) Guard(() => files.Add(macros.Collect(new Lexer(text, path).Run())));
        // Con un file illeggibile mancherebbero macro e tabelle: gli errori successivi sarebbero falsi.
        if (diags.Count > 0) return new("", diags);

        var ast = new ProgramAst();
        foreach (var f in files) Guard(() => new Parser(macros.Expand(f), ast).Run());
        if (diags.Count > 0) return new("", diags);

        var gen = new Generator(ast, diags);
        var code = gen.Run();
        return new(diags.Count > 0 ? "" : code, diags);
    }
}
