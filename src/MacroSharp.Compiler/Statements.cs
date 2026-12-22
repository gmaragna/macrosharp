namespace MacroSharp.Compiler;

/// <summary>Traduce il corpo di una routine. Ciò che non è una parola chiave passa a C# così com'è.</summary>
public sealed class Statements(List<Token> body, Token owner, Generator gen, Writer w, List<Token>? returns)
    : Cursor(body, new Token(TokenKind.Eof, "", owner.File, body.Count > 0 ? body[^1].Line : owner.Line, body.Count > 0 ? body[^1].Col : owner.Col, false))
{
    static readonly HashSet<string> Operators = ["&&", "||", "==", "!=", "<", ">", "<=", ">=", "+", "-", "*", "/", "%", "??", "?", "?.", ".", "is", "as", "^", "&", "|"];

    // Transazioni e cicli aperti, dal più esterno: servono a confermare le transazioni prima di uscire.
    readonly List<string?> _open = [];
    int _n;

    public void Run() { while (!AtEnd) Statement(); }

    string Name(string p) => $"ms_{p}{_n++}";

    void Block(Token at)
    {
        Expect("{");
        w.At(at).Put(" {");
        while (!Peek().Is("}")) { if (AtEnd) Expect("}"); Statement(); }
        w.Tok(Next());
    }

    void BlockOrStatement(Token at)
    {
        if (Peek().Is("{")) { Block(at); return; }
        w.Put(" {"); Statement(); w.Put(" }");
    }

    /// <summary>Condizione con o senza parentesi: 'if (a) x;' oppure 'if a { }'.</summary>
    List<Token> Condition()
    {
        if (Peek().Is("("))
        {
            int start = P;
            var inner = Group();
            if (!Operators.Contains(Peek().Text)) return NonEmpty(inner, "Condizione");
            P = start;
        }
        var e = NonEmpty(Until("{", ";"), "Condizione");
        if (!Peek().Is("{")) throw new CompileException(e[0], "MS0201", "Senza graffe la condizione va tra parentesi");
        return e;
    }

    void Commit(bool toLoop)
    {
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            if (_open[i] is { } s) w.Put($" {s}.Commit();");
            else if (toLoop) return;
        }
    }

    void Statement()
    {
        var t = Peek();
        w.At(t).Put(" ");
        if (t.Is("{")) { Block(t); return; }
        if (Accept(";")) return;
        if (t.Is(Kw.CSharp) && Peek(1).Kind == TokenKind.Raw) { P++; w.Put("{"); w.Tok(Next()); w.Put("\n}"); return; }

        if (Accept(Kw.Var)) Var();
        else if (Accept(Kw.If))
        {
            w.Put("if ("); gen.Expr(Condition()); w.Put(")");
            BlockOrStatement(t);
            if (Accept(Kw.Else)) { w.Put(" else"); BlockOrStatement(t); }
        }
        else if (Accept(Kw.While)) { w.Put("while ("); gen.Expr(Condition()); w.Put(")"); Loop(t); }
        else if (Accept(Kw.For))
        {
            var v = Ident("Nome della variabile");
            Expect(Kw.In);
            var from = NonEmpty(Until("..", "{", ";"), "Valore iniziale");
            Expect("..");
            var to = NonEmpty(Until("{", ";"), "Valore finale");
            w.Put($"for (var {v.Text} ="); gen.Expr(from); w.Put($"; {v.Text} <= ("); gen.Expr(to); w.Put($"); {v.Text}++)");
            Loop(t);
        }
        else if (Accept(Kw.Each)) Each(t);
        else if (Accept(Kw.Update))
        {
            var (v, table) = Range(true);
            var s = Name("tx");
            w.Put($"using (var {s} = {Generator.Rt}.Scope()) {{ foreach (var {v.Text} in {Generator.Rt}.Upd(");
            Query(v, table);
            w.Put("))");
            _open.Add(s); Loop(t); _open.RemoveAt(_open.Count - 1);
            w.Put($" {s}.Commit(); }}");
        }
        else if (Accept(Kw.Delete))
        {
            if (Peek().Kind == TokenKind.Id && Peek(1).Is(Kw.In))
            {
                var (v, table) = Range(true);
                w.Put($"{Generator.Rt}.Del("); Query(v, table); w.Put(");");
            }
            else Call("DelOne", "Riga da eliminare");
            Expect(";");
        }
        else if (Accept(Kw.Save)) { Call("Save", "Riga da salvare"); Expect(";"); }
        else if (Accept(Kw.Tx))
        {
            var s = Name("tx");
            w.Put($"using (var {s} = {Generator.Rt}.Scope())");
            w.Put(" {");
            _open.Add(s); Block(t); _open.RemoveAt(_open.Count - 1);
            w.Put($" {s}.Commit(); }}");
        }
        else if (Accept(Kw.Return) || Accept("return"))
        {
            var e = Until(";");
            Expect(";");
            if (e.Count > 0 && returns == null) throw new CompileException(e[0], "MS0205", $"Una '{Kw.Proc}' non restituisce valori: usa '{Kw.Func}'");
            if (e.Count == 0 && returns != null) throw new CompileException(t, "MS0205", $"Dopo '{Kw.Return}' serve il valore da restituire");
            if (e.Count == 0 || !_open.Any(x => x != null)) { w.Put("{"); Commit(false); w.Put(" return"); gen.Expr(e); w.Put("; }"); return; }
            var r = Name("r");
            w.Put("{"); foreach (var x in returns!) w.Put(x.Text); w.Put($" {r} ="); gen.Expr(e); w.Put(";");
            Commit(false); w.Put($" return {r}; }}");
        }
        else if (Peek(1).Is(";") && (Accept(Kw.Break) || Accept("break"))) { w.Put("{"); Commit(true); w.Put(" break; }"); Expect(";"); }
        else if (Peek(1).Is(";") && (Accept(Kw.Next) || Accept("continue"))) { w.Put("{"); Commit(true); w.Put(" continue; }"); Expect(";"); }
        else if (Accept(Kw.Try))
        {
            w.Put("try"); Block(t);
            var c = Expect(Kw.Catch);
            bool par = Accept("(");
            var v = Peek().Kind == TokenKind.Id ? Next().Text : null;
            if (par) Expect(")");
            w.Put($" catch (global::System.Exception{(v == null ? "" : " " + v)})"); Block(c);
        }
        else if (Accept(Kw.Out)) { w.Put($"{Generator.Rt}.Out("); gen.Expr(Until(";")); w.Put(");"); Expect(";"); }
        else if (Accept(Kw.Error)) { w.Put("throw new global::MacroSharp.Runtime.MsError("); gen.Expr(NonEmpty(Until(";"), "Messaggio")); w.Put(");"); Expect(";"); }
        else
        {
            var e = Until(";");
            if (e.Count == 0) throw new CompileException(t, "MS0204", $"'{t.Text}' non previsto qui");
            Expect(";");
            gen.Expr(e); w.Put(";");
        }
    }

    void Call(string method, string what) { w.Put($"{Generator.Rt}.{method}("); gen.Expr(NonEmpty(Until(";"), what)); w.Put(");"); }

    void Loop(Token at) { _open.Add(null); BlockOrStatement(at); _open.RemoveAt(_open.Count - 1); }

    void Var()
    {
        var n = Ident("Nome della variabile");
        if (Accept(":")) foreach (var x in Type()) w.Tok(x); else w.Put("var");
        w.Put(" ").Tok(n);
        if (Accept("=")) { w.Put(" ="); gen.Expr(NonEmpty(Until(";"), "Valore")); }
        Expect(";");
        w.Put(";");
    }

    (Token Var, Token Table) Range(bool needTable)
    {
        var v = Ident("Nome della variabile");
        Expect(Kw.In);
        var tb = Ident("Nome della tabella");
        if (needTable && !gen.IsTable(tb.Text)) throw new CompileException(tb, "MS0302", $"Tabella '{tb.Text}' non definita");
        return (v, tb);
    }

    void Each(Token t)
    {
        if (Peek(2).Kind == TokenKind.Id && gen.IsTable(Peek(2).Text) && !Peek(3).Is("."))
        {
            var (v, table) = Range(true);
            w.Put($"foreach (var {v.Text} in {Generator.Rt}.Read("); Query(v, table); w.Put("))");
        }
        else
        {
            var v = Ident("Nome della variabile");
            Expect(Kw.In);
            var src = NonEmpty(Until(Kw.Where, Kw.By, "{", ";"), "Elenco");
            w.Put($"foreach (var {v.Text} in ("); gen.Expr(src); w.Put(")"); Clauses(v); w.Put(")");
        }
        Loop(t);
    }

    void Query(Token v, Token table) { w.Put($"{table.Text}.All"); Clauses(v); }

    void Clauses(Token v)
    {
        if (Accept(Kw.Where)) { w.Put($".Where({v.Text} =>"); gen.Expr(NonEmpty(Until(Kw.By, "{", ";"), "Condizione")); w.Put(")"); }
        if (!Accept(Kw.By)) return;
        bool first = true;
        do
        {
            var e = NonEmpty(Until(",", Kw.Desc, "{", ";"), "Ordinamento");
            w.Put($".{(first ? "OrderBy" : "ThenBy")}{(Accept(Kw.Desc) ? "Descending" : "")}({v.Text} =>"); gen.Expr(e); w.Put(")");
            first = false;
        } while (Accept(","));
    }
}
