using System.Text;

namespace MacroSharp.Compiler;

/// <param name="Example">Sorgente completo: i test lo compilano davvero.</param>
public sealed record HelpTopic(string Word, string Group, string Title, string Text, string Syntax, string Example);

/// <summary>Guida del linguaggio: usata da F1, dall'IntelliSense e da docs/guida.md.</summary>
public static class Help
{
    const string Cliente = "tbl Cliente\n{\n    Nome: text[100] req;\n    Fido: dec = 1000;\n}\n\n";

    static string Prog(string body) => "proc Main()\n{\n    " + body.Replace("\n", "\n    ") + "\n}";

    public static readonly List<HelpTopic> Topics =
    [
        new("primi passi", "Concetti", "Primi passi",
            "Un progetto è formato da file .mcs. Il programma parte da 'proc Main()'. Tabelle, funzioni e macro si vedono da tutti i file del progetto. Ogni istruzione termina con ';' e i blocchi stanno tra graffe.",
            "proc Main() { istruzioni }",
            Prog("var nome = inp(\"Come ti chiami? \");\nout \"Ciao {nome}!\";")),
        new("tipi", "Concetti", "Tipi di dato",
            "int e long: numeri interi. dec: decimale esatto, adatto agli importi. dbl: virgola mobile. bool: vero o falso. text: testo, con lunghezza massima text[n]. date: solo data. dt: data e ora. Il '?' dopo il tipo ammette il valore vuoto. I numeri con la virgola sono dec; per un dbl scrivi 1.5d.",
            "Nome: tipo;   Nome: tipo?;   Nome: text[lunghezza];",
            "tbl Articolo\n{\n    Descrizione: text[50];\n    Prezzo: dec = 9.90;\n    Peso: dbl = 1.5d;\n    Attivo: bool = true;\n    Scadenza: date?;\n    CreatoIl: dt = dt.Now;\n}\n\n" + Prog("var a = ins Articolo { Descrizione = \"Vite\" };\nout a.Descrizione, a.Prezzo;")),
        new("testi", "Concetti", "Testi ed espressioni",
            "Nei testi tra virgolette ciò che sta tra graffe viene calcolato, anche con un formato: {importo:0.00}. Per scrivere una graffa raddoppiala. Le espressioni sono quelle di C#, quindi puoi usare tutta la libreria .NET.",
            "\"testo {espressione} {espressione:formato}\"",
            Prog("var prezzo = 12.5;\nout \"Totale {prezzo * 2:0.00} euro\";\nout \"Graffe letterali: {{ }}\";\nout \"macro\".ToUpper(), Math.Max(3, 7);")),
        new("inp", "Concetti", "inp e num: leggere dalla tastiera",
            "inp mostra una domanda e restituisce il testo digitato. num converte un testo in dec e segnala un errore se non è un numero.",
            "inp(domanda)   num(testo)",
            Prog("var eta = num(inp(\"Quanti anni hai? \"));\nif (eta >= 18) out \"Maggiorenne\";")),
        new("All", "Concetti", "All: tutte le righe di una tabella",
            "Tabella.All è una query LINQ: filtri, conteggi e somme vengono eseguiti dal database.",
            "Tabella.All",
            Cliente + Prog("ins Cliente { Nome = \"Rossi\" };\nout Cliente.All.Count(c => c.Fido > 500);\nvar primo = Cliente.All.FirstOrDefault(c => c.Nome == \"Rossi\");\nout primo?.Nome;")),

        new(Kw.Table, "Oggetti", "Tabella",
            "Definisce una tabella e la classe che ne rappresenta una riga. Se non indichi una chiave viene aggiunto 'Id: int auto'. Un campo che ha come tipo un'altra tabella è un collegamento. Il database SQLite viene creato all'avvio e i campi nuovi si aggiungono senza perdere dati.",
            $"{Kw.Table} Nome {{ Campo: tipo; ... }}",
            Cliente + "tbl Ordine\n{\n    Cliente: Cliente req;\n    Data: date = date.FromDateTime(dt.Today);\n    Importo: dec;\n\n    func Iva(): dec { ret Importo * 0.22; }\n}\n\n" + Prog("var c = ins Cliente { Nome = \"Rossi\" };\nvar o = ins Ordine { Cliente = c, Importo = 100 };\nout o.Iva();")),
        new(Kw.Extend, "Oggetti", "Estendere una tabella",
            "Aggiunge campi, eventi e funzioni a una tabella già definita, anche in un altro file.",
            $"{Kw.Extend} Tabella {{ Campo: tipo; ... }}",
            Cliente + "ext Cliente\n{\n    Telefono: text[20]?;\n    func Etichetta(): text { ret \"{Nome} ({Telefono})\"; }\n}\n\n" + Prog("out (ins Cliente { Nome = \"Rossi\", Telefono = \"0123\" }).Etichetta();")),
        new(Kw.Proc, "Oggetti", "Procedura",
            "Una sequenza di istruzioni che non restituisce un valore. I parametri si scrivono nome: tipo e possono avere un valore predefinito. Il programma parte da proc Main().",
            $"{Kw.Proc} Nome(parametro: tipo = valore) {{ istruzioni }}",
            "proc Saluta(nome: text, volte: int = 1)\n{\n    for i in 1..volte { out \"Ciao {nome}\"; }\n}\n\n" + Prog("Saluta(\"Anna\");\nSaluta(\"Luca\", 2);")),
        new(Kw.Func, "Oggetti", "Funzione",
            $"Come {Kw.Proc}, ma restituisce un valore con '{Kw.Return}'. Il tipo restituito si scrive dopo i parametri.",
            $"{Kw.Func} Nome(parametro: tipo): tipo {{ {Kw.Return} valore; }}",
            "func Ivato(prezzo: dec, aliquota: dec = 22): dec\n{\n    ret prezzo * (1 + aliquota / 100);\n}\n\n" + Prog("out Ivato(100), Ivato(100, 10);")),
        new(Kw.Using, "Oggetti", "Namespace .NET",
            "Rende disponibili i tipi di un namespace .NET in tutto il progetto. Va scritto fuori dalle procedure.",
            $"{Kw.Using} Namespace;",
            "using System.Text.Json;\n\n" + Prog("out JsonSerializer.Serialize(new { Nome = \"Rossi\", Fido = 10 });")),

        new(Kw.Macro, "Macro e C#", "Macro",
            "Un pezzo di codice con parametri che viene copiato, con i valori sostituiti, dove lo richiami con 'use'. Può generare tabelle, campi, funzioni o istruzioni. Scrivi T per usare il parametro da solo e $T per unirlo a un nome o inserirlo in un testo. Vale anche nei blocchi cs.",
            $"{Kw.Macro} Nome(A, B) {{ codice }}",
            Cliente + "mac Audit(T)\n{\n    ext T\n    {\n        ModificatoIl: dt?;\n        on upd { ModificatoIl = dt.Now; }\n    }\n\n    proc Elenca$T() { each r in T { out \"$T\", r.Id, r.ModificatoIl; } }\n}\n\nuse Audit(Cliente);\n\n" + Prog("ins Cliente { Nome = \"Rossi\" };\nElencaCliente();")),
        new(Kw.Use, "Macro e C#", "Richiamare una macro",
            "Espande una macro nel punto in cui la scrivi. Funziona fuori dalle procedure, dentro le tabelle e tra le istruzioni.",
            $"{Kw.Use} Macro(valore, ...);",
            "mac Scambia(a, b)\n{\n    { var tmp = a; a = b; b = tmp; }\n}\n\n" + Prog("var x = 1;\nvar y = 2;\nuse Scambia(x, y);\nout x, y;")),
        new(Kw.CSharp, "Macro e C#", "Blocco C#",
            "Inserisce C# puro. Tra le istruzioni vede le variabili locali; fuori dalle procedure definisce classi; dentro una tabella aggiunge membri.",
            $"{Kw.CSharp} {{ codice C# }}",
            "cs\n{\n    public static class Strumenti\n    {\n        public static int Doppio(int n) => n * 2;\n    }\n}\n\n" + Prog("var n = 5;\ncs\n{\n    var q = from i in Enumerable.Range(1, n) where i % 2 == 0 select i;\n    Console.WriteLine($\"Pari: {q.Count()}\");\n}\nout Strumenti.Doppio(n);")),

        new(Kw.Key, "Campi", "Chiave",
            "Indica il campo chiave della tabella. Senza, la chiave è Id: int auto.",
            $"{Kw.Key} Campo: tipo;",
            "tbl Prodotto\n{\n    key Codice: text[10];\n    Prezzo: dec;\n}\n\n" + Prog("ins Prodotto { Codice = \"V01\", Prezzo = 0.15 };\nout Prodotto.All.Single(p => p.Codice == \"V01\").Prezzo;")),
        new(Kw.Auto, "Campi", "Numero progressivo",
            "Fa assegnare al database il valore della chiave. Vale per chiavi int o long.",
            $"{Kw.Key} Campo: int {Kw.Auto};",
            "tbl Fattura\n{\n    key Numero: int auto;\n    Totale: dec;\n}\n\n" + Prog("var f = ins Fattura { Totale = 50 };\nout \"Fattura numero {f.Numero}\";")),
        new(Kw.Required, "Campi", "Campo obbligatorio",
            "Impedisce di salvare la riga se il campo è vuoto. Vale per testi, date, collegamenti e tipi con '?'.",
            $"Campo: tipo {Kw.Required};",
            "tbl Contatto\n{\n    Nome: text[50] req;\n    Eta: int? req;\n}\n\n" + Prog("try { ins Contatto { Nome = \"Anna\" }; }\ncatch (e) { out e.Message; }")),
        new(Kw.Unique, "Campi", "Valore unico",
            "Impedisce che due righe abbiano lo stesso valore nel campo.",
            $"Campo: tipo {Kw.Unique};",
            "tbl Utente\n{\n    Email: text[200] req uniq;\n}\n\n" + Prog("ins Utente { Email = \"a@example.com\" };\ntry { ins Utente { Email = \"a@example.com\" }; }\ncatch (e) { out e.Message; }")),
        new(Kw.On, "Campi", "Eventi della tabella",
            $"Esegue istruzioni prima di inserire ({Kw.Insert}), modificare ({Kw.Update}) o eliminare ({Kw.Delete}) una riga. Un '{Kw.Error}' nell'evento blocca l'operazione. Puoi scrivere più blocchi per lo stesso evento.",
            $"{Kw.On} {Kw.Insert} {{ istruzioni }}",
            "tbl Conto\n{\n    Saldo: dec;\n    on ins { if (Saldo < 0) err \"Il saldo iniziale non può essere negativo\"; }\n    on del { if (Saldo != 0) err \"Il conto non è vuoto\"; }\n}\n\n" + Prog("var c = ins Conto { Saldo = 10 };\ntry { del c; }\ncatch (e) { out e.Message; }")),

        new(Kw.Insert, "Dati", "Inserire una riga",
            "Crea e salva una riga. È anche un'espressione: restituisce la riga salvata, con la chiave assegnata.",
            $"{Kw.Insert} Tabella {{ Campo = valore, ... }};",
            Cliente + Prog("ins Cliente { Nome = \"Rossi\", Fido = 2000 };\nvar b = ins Cliente { Nome = \"Bianchi\" };\nout b.Id;")),
        new(Kw.Each, "Dati", "Scorrere righe o elenchi",
            $"Esegue il blocco per ogni riga di una tabella o per ogni elemento di un elenco .NET. Serve solo a leggere: per modificare le righe usa '{Kw.Update}'.",
            $"{Kw.Each} x {Kw.In} Tabella {Kw.Where} condizione {Kw.By} campo {{ istruzioni }}",
            Cliente + Prog("ins Cliente { Nome = \"Rossi\" };\neach c in Cliente where c.Fido > 500 by c.Nome { out c.Nome; }\neach n in new[] { 3, 1, 2 } by n { out n; }")),
        new(Kw.Update, "Dati", "Modificare righe",
            "Esegue il blocco per ogni riga trovata e salva le modifiche in un'unica transazione: se qualcosa va storto non cambia nulla.",
            $"{Kw.Update} x {Kw.In} Tabella {Kw.Where} condizione {{ x.Campo = valore; }}",
            Cliente + Prog("ins Cliente { Nome = \"Rossi\", Fido = 2000 };\nupd c in Cliente where c.Fido > 1000 { c.Fido *= 1.1; }\neach c in Cliente { out c.Nome, c.Fido; }")),
        new(Kw.Delete, "Dati", "Eliminare righe",
            "Elimina le righe che rispettano la condizione, oppure una riga già letta. Senza condizione svuota la tabella. Una riga collegata ad altre non viene eliminata.",
            $"{Kw.Delete} x {Kw.In} Tabella {Kw.Where} condizione;   {Kw.Delete} riga;",
            Cliente + Prog("var r = ins Cliente { Nome = \"Rossi\" };\nins Cliente { Nome = \"Bianchi\", Fido = 0 };\ndel c in Cliente where c.Fido == 0;\ndel r;\nout Cliente.All.Count();")),
        new(Kw.Save, "Dati", "Salvare una riga",
            "Salva le modifiche fatte a una singola riga.",
            $"{Kw.Save} riga;",
            Cliente + Prog("var c = ins Cliente { Nome = \"Rossi\" };\nc.Fido = 3000;\nsave c;")),
        new(Kw.Where, "Dati", "Filtro",
            $"Condizione che le righe devono rispettare, in {Kw.Each}, {Kw.Update} e {Kw.Delete}. Può attraversare i collegamenti, ad esempio o.Cliente.Nome.",
            $"{Kw.Where} condizione",
            Cliente + Prog("ins Cliente { Nome = \"Rossi\" };\neach c in Cliente where c.Fido >= 1000 && c.Nome.StartsWith(\"R\") { out c.Nome; }")),
        new(Kw.By, "Dati", "Ordinamento",
            $"Ordina il risultato per uno o più valori. '{Kw.Desc}' inverte l'ordine del valore che lo precede.",
            $"{Kw.By} campo {Kw.Desc}, altroCampo",
            Cliente + Prog("ins Cliente { Nome = \"Rossi\", Fido = 5 };\nins Cliente { Nome = \"Bianchi\", Fido = 9 };\neach c in Cliente by c.Fido desc, c.Nome { out c.Nome; }")),
        new(Kw.Desc, "Dati", "Ordine decrescente",
            $"Si scrive dopo un valore di '{Kw.By}' per ordinare dal più grande al più piccolo.",
            $"{Kw.By} campo {Kw.Desc}",
            Prog("each n in new[] { 1, 3, 2 } by n desc { out n; }")),
        new(Kw.Tx, "Dati", "Transazione",
            "Le operazioni nel blocco vengono confermate tutte insieme alla fine. Un errore le annulla tutte, anche se catturato dentro il blocco.",
            $"{Kw.Tx} {{ istruzioni }}",
            Cliente + Prog("try\n{\n    tx\n    {\n        ins Cliente { Nome = \"Rossi\" };\n        err \"Ripensamento\";\n    }\n}\ncatch (e) { out e.Message, Cliente.All.Count(); }")),

        new(Kw.Var, "Istruzioni", "Variabile",
            "Dichiara una variabile. Il tipo si ricava dal valore, oppure si indica dopo i due punti.",
            $"{Kw.Var} nome = valore;   {Kw.Var} nome: tipo = valore;",
            Prog("var conta = 0;\nvar nota: text? = null;\nvar nomi: List<text> = [\"Anna\", \"Luca\"];\nconta += nomi.Count;\nout conta, nota ?? \"nessuna nota\";")),
        new(Kw.If, "Istruzioni", "Condizione",
            "Esegue un blocco solo se la condizione è vera. Le parentesi sono facoltative quando usi le graffe.",
            $"{Kw.If} condizione {{ ... }} {Kw.Else} {{ ... }}",
            Prog("var n = 7;\nif n > 10 { out \"grande\"; }\nelse if n > 5 { out \"medio\"; }\nelse { out \"piccolo\"; }\nif (n == 7) out \"sette\";")),
        new(Kw.Else, "Istruzioni", "Altrimenti",
            $"Blocco eseguito quando la condizione di '{Kw.If}' è falsa.",
            $"{Kw.If} condizione {{ ... }} {Kw.Else} {{ ... }}",
            Prog("if dt.Now.Hour < 12 { out \"Buongiorno\"; }\nelse { out \"Buon pomeriggio\"; }")),
        new(Kw.While, "Istruzioni", "Ripeti finché",
            "Ripete il blocco finché la condizione resta vera.",
            $"{Kw.While} condizione {{ istruzioni }}",
            Prog("var n = 1;\nwhile n < 100 { n *= 2; }\nout n;")),
        new(Kw.For, "Istruzioni", "Contatore",
            "Ripete il blocco con un contatore che va dal primo all'ultimo valore, compresi.",
            $"{Kw.For} i {Kw.In} primo..ultimo {{ istruzioni }}",
            Prog("var somma = 0;\nfor i in 1..10 { somma += i; }\nout somma;")),
        new(Kw.In, "Istruzioni", "In",
            $"Separa la variabile da ciò che scorre in {Kw.Each}, {Kw.For}, {Kw.Update} e {Kw.Delete}.",
            $"{Kw.Each} x {Kw.In} elenco   {Kw.For} i {Kw.In} 1..10",
            Prog("each p in \"uno due\".Split(' ') { out p; }")),
        new(Kw.Return, "Istruzioni", "Restituire un valore",
            "Termina la procedura o la funzione; nelle funzioni indica il valore restituito. Dentro upd e tx conferma prima le modifiche.",
            $"{Kw.Return} valore;   {Kw.Return};",
            "func Segno(n: int): text\n{\n    if (n < 0) ret \"negativo\";\n    ret \"positivo o zero\";\n}\n\n" + Prog("out Segno(-3);")),
        new(Kw.Break, "Istruzioni", "Uscire dal ciclo",
            "Interrompe il ciclo più interno.", $"{Kw.Break};",
            Prog("for i in 1..100 { if (i * i > 50) brk; out i; }")),
        new(Kw.Next, "Istruzioni", "Passare al giro successivo",
            "Salta il resto del blocco e passa all'elemento successivo del ciclo.", $"{Kw.Next};",
            Prog("for i in 1..5 { if (i == 3) next; out i; }")),
        new(Kw.Try, "Istruzioni", "Gestire gli errori",
            $"Esegue un blocco e, se si verifica un errore, passa a '{Kw.Catch}'.",
            $"{Kw.Try} {{ ... }} {Kw.Catch} (e) {{ ... }}",
            Prog("try { out num(\"abc\"); }\ncatch (e) { out \"Errore: {e.Message}\"; }")),
        new(Kw.Catch, "Istruzioni", "Catturare un errore",
            $"Segue '{Kw.Try}'. La variabile tra parentesi, facoltativa, contiene l'errore: e.Message ne è la descrizione.",
            $"{Kw.Try} {{ ... }} {Kw.Catch} (e) {{ ... }}",
            Prog("try { err \"Qualcosa non va\"; }\ncatch { out \"Continuo lo stesso\"; }")),
        new(Kw.Out, "Istruzioni", "Scrivere a video",
            "Scrive una riga. Più valori separati da virgola vengono divisi da uno spazio.",
            $"{Kw.Out} valore, valore;",
            Prog("out \"Ciao\";\nout \"Oggi è\", dt.Today.DayOfWeek;\nout;")),
        new(Kw.Error, "Istruzioni", "Segnalare un errore",
            "Interrompe con un messaggio. Se nessuno lo cattura il programma termina mostrandolo; in un evento di tabella blocca il salvataggio.",
            $"{Kw.Error} messaggio;",
            "proc Preleva(importo: dec)\n{\n    if (importo <= 0) err \"Importo non valido: {importo}\";\n    out \"Prelevati\", importo;\n}\n\n" + Prog("try { Preleva(-5); }\ncatch (e) { out e.Message; }")),
        new("true", "Valori", "Vero", "Valore bool vero.", "true", Prog("var ok = true;\nif ok { out \"ok\"; }")),
        new("false", "Valori", "Falso", "Valore bool falso.", "false", Prog("var fatto = false;\nif !fatto { out \"da fare\"; }")),
        new("null", "Valori", "Valore vuoto", "Assenza di valore, ammessa solo nei tipi con '?'.", "null", Prog("var nota: text? = null;\nout nota == null;")),
        new("new", "Valori", "Creare un oggetto .NET",
            $"Crea un oggetto di una classe .NET. Per le righe di tabella usa '{Kw.Insert}', che le salva.",
            "new Classe(valori)",
            Prog("var voti = new Dictionary<text, int> { [\"Anna\"] = 9 };\nout voti[\"Anna\"];")),
    ];

    public static HelpTopic? Find(string word) =>
        Topics.FirstOrDefault(t => t.Word == word) ??
        (Kw.Types.ContainsKey(word) ? Topics.First(t => t.Word == "tipi") : word == "num" ? Topics.First(t => t.Word == "inp") : null);

    public static string Markdown()
    {
        var sb = new StringBuilder("# Guida di Macro#\n\nGenerata da `src/MacroSharp.Compiler/Help.cs` con `msc --guida docs/guida.md`. È la stessa guida che l'IDE apre con F1.\n");
        foreach (var g in Topics.GroupBy(t => t.Group))
        {
            sb.Append($"\n## {g.Key}\n");
            foreach (var t in g) sb.Append($"\n### `{t.Word}`: {t.Title}\n\n{t.Text}\n\n**Sintassi:** `{t.Syntax}`\n\n```text\n{t.Example}\n```\n");
        }
        return sb.ToString();
    }

    /// <summary>La guida come pagina unica; ogni voce ha come ancora la sua parola.</summary>
    public static string Html()
    {
        static string E(string s) => System.Net.WebUtility.HtmlEncode(s);
        static string Id(string s) => E(s.Replace(' ', '-'));
        var sb = new StringBuilder("""
            <!DOCTYPE html>
            <html lang="it"><head><meta charset="utf-8"><meta http-equiv="X-UA-Compatible" content="IE=edge"><title>Guida di Macro#</title><style>
            body { font: 15px/1.5 "Segoe UI", sans-serif; margin: 0; color: #1e1e1e; background: #fff; }
            .nav { position: fixed; top: 0; bottom: 0; width: 170px; overflow: auto; padding: 12px 16px; background: #f3f3f3; }
            .nav b { display: block; margin-top: 10px; } .nav a { display: block; color: #0b5cad; text-decoration: none; }
            .main { margin-left: 202px; padding: 12px 28px; max-width: 820px; }
            .voce { padding-top: 10px; } .voce:target h3 { background: #fff3c4; }
            pre { background: #f6f8fa; border: 1px solid #ddd; padding: 10px; overflow: auto; } code, pre { font-family: Consolas, monospace; }
            @media (prefers-color-scheme: dark) { body { color: #ddd; background: #1e1e1e; } .nav, pre { background: #2a2a2a; border-color: #444; } .nav a { color: #6cb6ff; } .voce:target h3 { background: #5a4a10; } }
            </style></head><body><div class="nav">
            """);
        foreach (var g in Topics.GroupBy(t => t.Group))
        {
            sb.Append($"<b>{E(g.Key)}</b>");
            foreach (var t in g) sb.Append($"<a href=\"#{Id(t.Word)}\">{E(t.Word)}</a>");
        }
        sb.Append("</div><div class=\"main\"><h1>Guida di Macro#</h1>");
        foreach (var t in Topics)
            sb.Append($"\n<div class=\"voce\" id=\"{Id(t.Word)}\"><h3><code>{E(t.Word)}</code>: {E(t.Title)}</h3><p>{E(t.Text)}</p><p><b>Sintassi:</b> <code>{E(t.Syntax)}</code></p><pre>{E(t.Example)}</pre></div>");
        // Parole spiegate nella voce di un'altra: ancore vuote, così F1 le trova lo stesso.
        foreach (var w in Kw.All.Concat(Kw.Types.Keys).Append("num").Distinct().Where(w => Topics.All(t => t.Word != w)))
            if (Find(w) is { } t) sb.Replace($"<div class=\"voce\" id=\"{Id(t.Word)}\">", $"<div class=\"voce\" id=\"{Id(t.Word)}\"><a id=\"{E(w)}\"></a>");
        return sb.Append("</div></body></html>\n").ToString();
    }
}
