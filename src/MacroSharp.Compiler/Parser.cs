namespace MacroSharp.Compiler;

public sealed class Table(Token name)
{
    public Token Name { get; } = name;
    public List<Field> Fields { get; } = [];
    public List<(string Event, List<Token> Body)> Hooks { get; } = [];
    public List<Routine> Routines { get; } = [];
    public List<Token> Raw { get; } = [];
    public Field Key => Fields.First(f => f.IsKey);
}

public sealed record Field(Token Name, Token Type, List<Token> TypeTokens, int? Length, bool Nullable,
    bool IsKey, bool Auto, bool Required, bool Unique, List<Token> Default);

public sealed record Param(Token Name, List<Token> Type, List<Token> Default);

public sealed record Routine(Token Name, List<Param> Params, List<Token>? Returns, List<Token> Body);

public sealed class ProgramAst
{
    public List<List<Token>> Usings { get; } = [];
    public Dictionary<string, Table> Tables { get; } = [];
    public List<(Token Target, Table Members)> Extensions { get; } = [];
    public List<Routine> Routines { get; } = [];
    public List<Token> Raw { get; } = [];
}

/// <summary>Cursore sui token, condiviso tra dichiarazioni e istruzioni.</summary>
public class Cursor(List<Token> toks, Token end)
{
    protected int P;
    public Token Peek(int o = 0) => P + o < toks.Count ? toks[P + o] : end;
    public bool AtEnd => P >= toks.Count || toks[P].Kind == TokenKind.Eof;
    public Token Next() { var t = Peek(); P++; return t; }
    public bool Accept(string s) { if (!Peek().Is(s)) return false; P++; return true; }

    public Token Expect(string s)
    {
        if (Peek().Is(s)) return Next();
        // Un ';' mancante va segnalato dove finisce l'istruzione, non sulla riga dopo.
        var at = s == ";" && P > 0 ? toks[P - 1] : Peek();
        throw new CompileException(at, "MS0201", $"Manca '{s}'" + (at == Peek() && !AtEnd ? $" prima di '{at.Text}'" : ""));
    }

    public Token Ident(string what)
    {
        if (Peek().Kind == TokenKind.Id && !Peek().Text.Contains('$')) return Next();
        throw new CompileException(Peek(), "MS0202", $"{what} atteso" + (AtEnd ? "" : $", trovato '{Peek().Text}'"));
    }

    /// <summary>Contenuto di un blocco { ... }, senza le graffe.</summary>
    public List<Token> Block()
    {
        if (!Peek().Is("{")) Expect("{");
        return Group();
    }

    public List<Token> Group()
    {
        int close = MacroExpander.Matching(toks, P), start = P + 1;
        P = close + 1;
        return toks.GetRange(start, close - start);
    }

    /// <summary>Legge un'espressione fino a uno dei terminatori, ignorando ciò che sta tra parentesi.</summary>
    public List<Token> Until(params string[] stops)
    {
        int start = P;
        while (!AtEnd)
        {
            // In 'new[] { 1, 2 }' la graffa apre l'elenco dei valori, non il blocco.
            bool array = Peek().Is("{") && P - start >= 2 && toks[P - 1].Is("]") && toks[P - 2].Is("[");
            if (!array && stops.Any(Peek().Is)) break;
            if (Peek().Is("}") || Peek().Is(")") || Peek().Is("]")) break;
            if (Peek().Is("(") || Peek().Is("[") || Peek().Is("{")) P = MacroExpander.Matching(toks, P) + 1;
            else P++;
        }
        return toks.GetRange(start, P - start);
    }

    public List<Token> NonEmpty(List<Token> e, string what) =>
        e.Count > 0 ? e : throw new CompileException(Peek(), "MS0203", $"{what} mancante");

    public List<Token> Type()
    {
        int start = P;
        Ident("Tipo");
        while (Accept(".") || Accept("::")) Ident("Tipo");
        if (Accept("<"))
        {
            do Type(); while (Accept(","));
            Expect(">");
        }
        while (true)
        {
            if (Accept("?")) continue;
            if (Peek().Is("[") && Peek(1).Is("]")) { P += 2; continue; }
            break;
        }
        return toks.GetRange(start, P - start);
    }
}

public sealed class Parser(List<Token> toks, ProgramAst ast) : Cursor(toks, toks[^1])
{
    public void Run()
    {
        while (!AtEnd)
        {
            var t = Peek();
            if (Accept(Kw.Using)) { ast.Usings.Add(NonEmpty(Until(";"), "Namespace")); Expect(";"); }
            else if (Accept(Kw.Table))
            {
                var tb = new Table(Ident("Nome della tabella"));
                Members(tb);
                if (!ast.Tables.TryAdd(tb.Name.Text, tb)) throw new CompileException(tb.Name, "MS0301", $"Tabella '{tb.Name.Text}' già definita: per aggiungere campi usa '{Kw.Extend} {tb.Name.Text}'");
            }
            else if (Accept(Kw.Extend)) { var n = Ident("Nome della tabella"); var tb = new Table(n); Members(tb); ast.Extensions.Add((n, tb)); }
            else if (t.Is(Kw.Proc) || t.Is(Kw.Func)) ast.Routines.Add(Routine());
            else if (Accept(Kw.CSharp)) ast.Raw.Add(RawToken());
            else throw new CompileException(t, "MS0204", $"'{t.Text}' non previsto qui: attesi {Kw.Table}, {Kw.Extend}, {Kw.Proc}, {Kw.Func}, {Kw.Macro}, {Kw.Use}, {Kw.Using} o {Kw.CSharp} {{ }}");
        }
    }

    Token RawToken() => Peek().Kind == TokenKind.Raw ? Next() : throw new CompileException(Peek(), "MS0201", $"Dopo '{Kw.CSharp}' serve un blocco {{ }}");

    Routine Routine()
    {
        bool func = Next().Is(Kw.Func);
        var name = Ident("Nome");
        Expect("(");
        var pars = new List<Param>();
        while (!Accept(")"))
        {
            if (pars.Count > 0) Expect(",");
            var n = Ident("Nome del parametro");
            Expect(":");
            var type = Type();
            pars.Add(new(n, type, Accept("=") ? NonEmpty(Until(","), "Valore predefinito") : []));
        }
        List<Token>? ret = null;
        if (func) { Expect(":"); ret = Type(); }
        else if (Peek().Is(":")) throw new CompileException(Peek(), "MS0205", $"Una '{Kw.Proc}' non restituisce valori: usa '{Kw.Func}'");
        return new(name, pars, ret, Block());
    }

    void Members(Table tb)
    {
        Expect("{");
        while (!Accept("}"))
        {
            if (AtEnd) Expect("}");
            var t = Peek();
            if (t.Is(Kw.On) && Peek(1).Kind == TokenKind.Id)
            {
                Next();
                var ev = Next();
                if (!ev.Is(Kw.Insert) && !ev.Is(Kw.Update) && !ev.Is(Kw.Delete)) throw new CompileException(ev, "MS0206", $"Evento '{ev.Text}' sconosciuto: usa {Kw.Insert}, {Kw.Update} o {Kw.Delete}");
                tb.Hooks.Add((ev.Text, Block()));
            }
            else if (t.Is(Kw.Proc) || t.Is(Kw.Func)) tb.Routines.Add(Routine());
            else if (t.Is(Kw.CSharp) && Peek(1).Kind == TokenKind.Raw) { Next(); tb.Raw.Add(RawToken()); }
            else tb.Fields.Add(FieldDecl());
        }
    }

    Field FieldDecl()
    {
        bool key = Peek().Is(Kw.Key) && !Peek(1).Is(":") && Accept(Kw.Key);
        var name = Ident("Nome del campo");
        Expect(":");
        var type = Ident("Tipo");
        int? len = null;
        if (Accept("["))
        {
            var n = Next();
            if (type.Text != "text" || !int.TryParse(n.Text, out var v) || v <= 0) throw new CompileException(n, "MS0207", "La lunghezza si indica solo per i testi, ad esempio text[100]");
            len = v;
            Expect("]");
        }
        bool nullable = Accept("?"), auto = false, req = false, uniq = false;
        while (Peek().Kind == TokenKind.Id)
        {
            var m = Next();
            if (m.Is(Kw.Auto)) auto = true;
            else if (m.Is(Kw.Required)) req = true;
            else if (m.Is(Kw.Unique)) uniq = true;
            else throw new CompileException(m, "MS0208", $"'{m.Text}' non previsto: attesi {Kw.Auto}, {Kw.Required}, {Kw.Unique}, '=' o ';'");
        }
        var def = Accept("=") ? NonEmpty(Until(";"), "Valore predefinito") : [];
        Expect(";");
        return new(name, type, [type], len, nullable, key, auto, req, uniq, def);
    }
}
