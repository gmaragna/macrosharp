using System.Text;

namespace MacroSharp.Compiler;

public enum TokenKind { Id, Num, Str, Sym, Raw, Eof }

/// <param name="Space">Vero se il token era preceduto da spazi.</param>
public sealed record Token(TokenKind Kind, string Text, string File, int Line, int Col, bool Space)
{
    public bool Is(string s) => Kind is TokenKind.Id or TokenKind.Sym && Text == s;
}

public sealed record Diagnostic(string File, int Line, int Col, string Code, string Message)
{
    public override string ToString() => $"{File}({Line},{Col}): error {Code}: {Message}";
}

public sealed class CompileException(Token at, string code, string message) : Exception(message)
{
    public Diagnostic Diagnostic { get; } = new(at.File, at.Line, at.Col, code, message);
}

public sealed class Lexer(string text, string file, int line = 1, int col = 1)
{
    static readonly string[] Symbols =
    [
        "??=", "<<=", "=>", "??", "?.", "&&", "||", "==", "!=", "<=", ">=", "+=", "-=", "*=", "/=", "%=", "++", "--", "..", "::", "<<"
    ];

    int _p, _line = line, _col = col;

    char Cur => At(0);
    char At(int o) => _p + o < text.Length ? text[_p + o] : '\0';

    void Adv(int n = 1)
    {
        for (; n > 0 && _p < text.Length; n--)
            if (text[_p++] == '\n') { _line++; _col = 1; } else _col++;
    }

    Token Make(TokenKind k, string s, int l, int c, bool sp) => new(k, s, file, l, c, sp);

    CompileException Fail(int l, int c, string code, string msg) => new(Make(TokenKind.Eof, "", l, c, false), code, msg);

    public List<Token> Run()
    {
        var res = new List<Token>();
        while (true)
        {
            int before = _p;
            SkipTrivia();
            bool sp = _p > before;
            int l = _line, c = _col, start = _p;
            if (_p >= text.Length) { res.Add(Make(TokenKind.Eof, "", l, c, sp)); return res; }

            if (char.IsLetter(Cur) || Cur is '_' or '$')
            {
                if (Cur == '$' && !(char.IsLetter(At(1)) || At(1) == '_')) throw Fail(l, c, "MS0001", "Carattere '$' non previsto");
                while (char.IsLetterOrDigit(Cur) || Cur is '_' or '$') Adv();
                var id = text[start.._p];
                res.Add(Make(TokenKind.Id, id, l, c, sp));
                if (id == Kw.CSharp) RawBlock(res);
            }
            else if (char.IsDigit(Cur)) res.Add(Make(TokenKind.Num, Number(), l, c, sp));
            else if (Cur == '"') res.Add(Make(TokenKind.Str, String(), l, c, sp));
            else if (Cur == '@' && At(1) == '"') { SkipCsString(); res.Add(Make(TokenKind.Str, text[start.._p], l, c, sp)); }
            else if (Cur == '\'') { SkipCsString(); res.Add(Make(TokenKind.Str, text[start.._p], l, c, sp)); }
            else
            {
                var s = Symbols.FirstOrDefault(x => string.CompareOrdinal(text, _p, x, 0, x.Length) == 0) ?? Cur.ToString();
                if (s.Length == 1 && !"{}()[];:,.<>=+-*/%!&|^~?".Contains(s[0])) throw Fail(l, c, "MS0001", $"Carattere '{s}' non previsto");
                Adv(s.Length);
                res.Add(Make(TokenKind.Sym, s, l, c, sp));
            }
        }
    }

    void SkipTrivia()
    {
        while (_p < text.Length)
        {
            if (char.IsWhiteSpace(Cur) || Cur == '\uFEFF') Adv();
            else if (Cur == '/' && At(1) == '/') { while (_p < text.Length && Cur != '\n') Adv(); }
            else if (Cur == '/' && At(1) == '*') SkipBlockComment();
            else return;
        }
    }

    void SkipBlockComment()
    {
        int l = _line, c = _col, end = text.IndexOf("*/", _p + 2, StringComparison.Ordinal);
        if (end < 0) throw Fail(l, c, "MS0002", "Commento non chiuso");
        Adv(end + 2 - _p);
    }

    /// <summary>I numeri con la virgola sono decimal, salvo suffisso esplicito (es. 1.5d).</summary>
    string Number()
    {
        int start = _p;
        if (Cur == '0' && At(1) is 'x' or 'X' && Cur == '0')
        {
            Adv(2);
            while (char.IsAsciiHexDigit(Cur) || Cur == '_') Adv();
            return text[start.._p];
        }
        bool frac = false;
        while (char.IsDigit(Cur) || Cur == '_') Adv();
        if (Cur == '.' && char.IsDigit(At(1))) { frac = true; Adv(); while (char.IsDigit(Cur) || Cur == '_') Adv(); }
        int digits = _p;
        while (char.IsLetter(Cur)) Adv();
        return text[start.._p] + (frac && digits == _p ? "m" : "");
    }

    /// <summary>Le stringhe sono sempre interpolate: "Ciao {Nome}". Le graffe letterali si raddoppiano.</summary>
    string String()
    {
        int l = _line, c = _col;
        var sb = new StringBuilder("\"");
        bool interpolated = false;
        Adv();
        while (true)
        {
            if (_p >= text.Length || Cur == '\n') throw Fail(l, c, "MS0003", "Testo non chiuso: manca \"");
            if (Cur == '"') { Adv(); break; }
            if (Cur == '\\') { sb.Append(Cur).Append(At(1)); Adv(2); continue; }
            if (Cur is '{' or '}' && At(1) == Cur) { sb.Append(Cur).Append(Cur); interpolated = true; Adv(2); continue; }
            if (Cur == '}') throw Fail(_line, _col, "MS0004", "Graffa '}' isolata nel testo: per scriverla usa '}}'");
            if (Cur == '{') { interpolated = true; Hole(sb); continue; }
            sb.Append(Cur); Adv();
        }
        sb.Append('"');
        return interpolated ? "$" + sb : sb.ToString();
    }

    void Hole(StringBuilder sb)
    {
        int l = _line, c = _col;
        Adv();
        int start = _p, sl = _line, sc = _col, depth = 0, split = -1;
        while (true)
        {
            if (_p >= text.Length || Cur == '\n') throw Fail(l, c, "MS0004", "Graffa '{' non chiusa nel testo: per scriverla usa '{{'");
            if (split < 0 && Cur is '"' or '\'') { SkipCsString(); continue; }
            if (Cur is '(' or '[' or '{') depth++;
            else if (Cur == '}' && depth == 0) break;
            else if (Cur is ')' or ']' or '}') depth--;
            else if (depth == 0 && split < 0 && Cur is ':' or ',') split = _p;
            Adv();
        }
        int exprEnd = split < 0 ? _p : split;
        var inner = new Lexer(text[start..exprEnd], file, sl, sc).Run();
        if (inner.Count == 1) throw Fail(l, c, "MS0004", "Espressione vuota tra graffe");
        sb.Append('{');
        foreach (var t in inner) sb.Append(t.Space ? " " : "").Append(t.Text);
        sb.Append(text, exprEnd, _p - exprEnd).Append('}');
        Adv();
    }

    void RawBlock(List<Token> res)
    {
        int p = _p, l = _line, c = _col;
        SkipTrivia();
        if (Cur != '{') { (_p, _line, _col) = (p, l, c); return; }
        int bl = _line, bc = _col;
        Adv();
        int start = _p, sl = _line, sc = _col, depth = 1;
        while (true)
        {
            if (_p >= text.Length) throw Fail(bl, bc, "MS0005", "Blocco C# non chiuso: manca '}'");
            if (Cur == '/' && At(1) == '/') { while (_p < text.Length && Cur != '\n') Adv(); continue; }
            if (Cur == '/' && At(1) == '*') { SkipBlockComment(); continue; }
            if (Cur is '"' or '\'' || Cur is '$' or '@' && At(1) is '"' or '$' or '@') { SkipCsString(); continue; }
            if (Cur == '{') depth++;
            if (Cur == '}' && --depth == 0) break;
            Adv();
        }
        res.Add(Make(TokenKind.Raw, text[start.._p], sl, sc, true));
        Adv();
    }

    /// <summary>Salta una stringa o un carattere C#: normale, verbatim, interpolata o raw.</summary>
    void SkipCsString()
    {
        int l = _line, c = _col;
        bool verbatim = false, interp = false;
        while (Cur is '$' or '@') { verbatim |= Cur == '@'; interp |= Cur == '$'; Adv(); }
        char q = Cur;
        if (q is not ('"' or '\'')) return;
        int quotes = 0;
        while (At(quotes) == '"') quotes++;
        if (quotes >= 3)
        {
            Adv(quotes);
            int end = text.IndexOf(new string('"', quotes), _p, StringComparison.Ordinal);
            if (end < 0) throw Fail(l, c, "MS0003", "Testo non chiuso");
            Adv(end + quotes - _p);
            return;
        }
        Adv();
        while (true)
        {
            if (_p >= text.Length || !verbatim && Cur == '\n') throw Fail(l, c, "MS0003", "Testo non chiuso");
            if (!verbatim && Cur == '\\') { Adv(2); continue; }
            if (verbatim && Cur == '"' && At(1) == '"') { Adv(2); continue; }
            if (interp && Cur == '{' && At(1) == '{') { Adv(2); continue; }
            if (interp && Cur == '{')
            {
                for (int d = 0; ;)
                {
                    if (_p >= text.Length) throw Fail(l, c, "MS0003", "Testo non chiuso");
                    if (Cur is '"' or '\'') { SkipCsString(); continue; }
                    if (Cur == '{') d++;
                    if (Cur == '}' && --d == 0) break;
                    Adv();
                }
            }
            bool stop = Cur == q;
            Adv();
            if (stop) return;
        }
    }
}
