using System.Text.RegularExpressions;

namespace MacroSharp.Compiler;

/// <summary>Espande le macro a livello di token, prima dell'analisi sintattica.</summary>
public sealed class MacroExpander
{
    sealed record MacroDef(Token Name, List<string> Params, List<Token> Body);

    const int MaxDepth = 50;
    readonly Dictionary<string, MacroDef> _macros = [];

    /// <summary>Toglie le definizioni dal file e le registra. Valgono per tutto il progetto.</summary>
    public List<Token> Collect(List<Token> toks)
    {
        var rest = new List<Token>();
        for (int i = 0; i < toks.Count;)
        {
            if (!toks[i].Is(Kw.Macro) || toks[i + 1].Kind != TokenKind.Id) { rest.Add(toks[i++]); continue; }
            var name = toks[++i];
            i++;
            if (!toks[i].Is("(")) throw new CompileException(toks[i], "MS0101", $"Dopo '{Kw.Macro} {name.Text}' serve l'elenco dei parametri tra parentesi");
            var pars = new List<string>();
            for (i++; !toks[i].Is(")"); i++)
            {
                if (toks[i].Is(",")) continue;
                if (toks[i].Kind != TokenKind.Id) throw new CompileException(toks[i], "MS0101", "Nome di parametro atteso");
                pars.Add(toks[i].Text);
            }
            i++;
            if (!toks[i].Is("{")) throw new CompileException(toks[i], "MS0101", $"Manca '{{' per il corpo della macro '{name.Text}'");
            int end = Matching(toks, i);
            var body = toks.GetRange(i + 1, end - i - 1);
            if (body.FirstOrDefault(t => t.Is(Kw.Macro)) is { } nested) throw new CompileException(nested, "MS0105", "Una macro non può contenere la definizione di un'altra macro");
            if (!_macros.TryAdd(name.Text, new(name, pars, body))) throw new CompileException(name, "MS0102", $"Macro '{name.Text}' già definita");
            i = end + 1;
        }
        return rest;
    }

    public List<Token> Expand(List<Token> toks, int depth = 0)
    {
        var res = new List<Token>();
        for (int i = 0; i < toks.Count; i++)
        {
            if (!(toks[i].Is(Kw.Use) && i + 2 < toks.Count && toks[i + 1].Kind == TokenKind.Id && toks[i + 2].Is("("))) { res.Add(toks[i]); continue; }
            var name = toks[i + 1];
            if (!_macros.TryGetValue(name.Text, out var m)) throw new CompileException(name, "MS0103", $"Macro '{name.Text}' non definita");
            if (depth >= MaxDepth) throw new CompileException(name, "MS0106", $"La macro '{name.Text}' richiama se stessa senza fine");
            int close = Matching(toks, i + 2);
            var args = Split(toks.GetRange(i + 3, close - i - 3));
            if (args.Count != m.Params.Count) throw new CompileException(name, "MS0104", $"La macro '{name.Text}' vuole {m.Params.Count} parametri, ne ha ricevuti {args.Count}");
            res.AddRange(Expand(Substitute(m, args), depth + 1));
            i = close;
            if (i + 1 < toks.Count && toks[i + 1].Is(";")) i++;
        }
        return res;
    }

    static List<Token> Substitute(MacroDef m, List<List<Token>> args)
    {
        var map = m.Params.Zip(args).ToDictionary(x => x.First, x => x.Second);
        var pattern = map.Count == 0 ? null : new Regex(@"\$(" + string.Join("|", map.Keys.OrderByDescending(k => k.Length)) + @")(?![A-Za-z0-9_])");
        var res = new List<Token>();
        foreach (var t in m.Body)
        {
            if (t.Kind == TokenKind.Id && map.TryGetValue(t.Text.TrimStart('$'), out var a))
                res.AddRange(a.Select((x, n) => n == 0 ? x with { Space = t.Space } : x));
            else if (pattern != null && t.Kind is TokenKind.Id or TokenKind.Str or TokenKind.Raw && t.Text.Contains('$'))
                res.Add(t with { Text = pattern!.Replace(t.Text, x => Join(map[x.Groups[1].Value])) });
            else res.Add(t);
        }
        return res;
    }

    static string Join(List<Token> t) => string.Concat(t.Select((x, i) => (i > 0 && x.Space ? " " : "") + x.Text));

    public static List<List<Token>> Split(List<Token> toks)
    {
        var res = new List<List<Token>>();
        if (toks.Count == 0) return res;
        var cur = new List<Token>();
        int d = 0;
        foreach (var t in toks)
        {
            if (t.Kind == TokenKind.Sym) d += t.Text is "(" or "[" or "{" ? 1 : t.Text is ")" or "]" or "}" ? -1 : 0;
            if (d == 0 && t.Is(",")) { res.Add(cur); cur = []; } else cur.Add(t);
        }
        res.Add(cur);
        return res;
    }

    public static int Matching(List<Token> toks, int open)
    {
        int d = 0;
        for (int i = open; i < toks.Count; i++)
        {
            if (toks[i].Kind != TokenKind.Sym) continue;
            if (toks[i].Text is "(" or "[" or "{") d++;
            else if (toks[i].Text is ")" or "]" or "}" && --d == 0) return i;
        }
        throw new CompileException(toks[open], "MS0006", $"'{toks[open].Text}' non ha la chiusura corrispondente");
    }
}
