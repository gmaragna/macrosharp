# Guida di Macro#

Generata da `src/MacroSharp.Compiler/Help.cs` con `msc --guida docs/guida.md`. È la stessa guida che l'IDE apre con F1.

## Concetti

### `primi passi`: Primi passi

Un progetto è formato da file .mcs. Il programma parte da 'proc Main()'. Tabelle, funzioni e macro si vedono da tutti i file del progetto. Ogni istruzione termina con ';' e i blocchi stanno tra graffe.

**Sintassi:** `proc Main() { istruzioni }`

```text
proc Main()
{
    var nome = inp("Come ti chiami? ");
    out "Ciao {nome}!";
}
```

### `tipi`: Tipi di dato

int e long: numeri interi. dec: decimale esatto, adatto agli importi. dbl: virgola mobile. bool: vero o falso. text: testo, con lunghezza massima text[n]. date: solo data. dt: data e ora. Il '?' dopo il tipo ammette il valore vuoto. I numeri con la virgola sono dec; per un dbl scrivi 1.5d.

**Sintassi:** `Nome: tipo;   Nome: tipo?;   Nome: text[lunghezza];`

```text
tbl Articolo
{
    Descrizione: text[50];
    Prezzo: dec = 9.90;
    Peso: dbl = 1.5d;
    Attivo: bool = true;
    Scadenza: date?;
    CreatoIl: dt = dt.Now;
}

proc Main()
{
    var a = ins Articolo { Descrizione = "Vite" };
    out a.Descrizione, a.Prezzo;
}
```

### `testi`: Testi ed espressioni

Nei testi tra virgolette ciò che sta tra graffe viene calcolato, anche con un formato: {importo:0.00}. Per scrivere una graffa raddoppiala. Le espressioni sono quelle di C#, quindi puoi usare tutta la libreria .NET.

**Sintassi:** `"testo {espressione} {espressione:formato}"`

```text
proc Main()
{
    var prezzo = 12.5;
    out "Totale {prezzo * 2:0.00} euro";
    out "Graffe letterali: {{ }}";
    out "macro".ToUpper(), Math.Max(3, 7);
}
```

### `inp`: inp e num: leggere dalla tastiera

inp mostra una domanda e restituisce il testo digitato. num converte un testo in dec e segnala un errore se non è un numero.

**Sintassi:** `inp(domanda)   num(testo)`

```text
proc Main()
{
    var eta = num(inp("Quanti anni hai? "));
    if (eta >= 18) out "Maggiorenne";
}
```

### `All`: All: tutte le righe di una tabella

Tabella.All è una query LINQ: filtri, conteggi e somme vengono eseguiti dal database.

**Sintassi:** `Tabella.All`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    ins Cliente { Nome = "Rossi" };
    out Cliente.All.Count(c => c.Fido > 500);
    var primo = Cliente.All.FirstOrDefault(c => c.Nome == "Rossi");
    out primo?.Nome;
}
```

## Oggetti

### `tbl`: Tabella

Definisce una tabella e la classe che ne rappresenta una riga. Se non indichi una chiave viene aggiunto 'Id: int auto'. Un campo che ha come tipo un'altra tabella è un collegamento. Il database SQLite viene creato all'avvio e i campi nuovi si aggiungono senza perdere dati.

**Sintassi:** `tbl Nome { Campo: tipo; ... }`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

tbl Ordine
{
    Cliente: Cliente req;
    Data: date = date.FromDateTime(dt.Today);
    Importo: dec;

    func Iva(): dec { ret Importo * 0.22; }
}

proc Main()
{
    var c = ins Cliente { Nome = "Rossi" };
    var o = ins Ordine { Cliente = c, Importo = 100 };
    out o.Iva();
}
```

### `ext`: Estendere una tabella

Aggiunge campi, eventi e funzioni a una tabella già definita, anche in un altro file.

**Sintassi:** `ext Tabella { Campo: tipo; ... }`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

ext Cliente
{
    Telefono: text[20]?;
    func Etichetta(): text { ret "{Nome} ({Telefono})"; }
}

proc Main()
{
    out (ins Cliente { Nome = "Rossi", Telefono = "0123" }).Etichetta();
}
```

### `proc`: Procedura

Una sequenza di istruzioni che non restituisce un valore. I parametri si scrivono nome: tipo e possono avere un valore predefinito. Il programma parte da proc Main().

**Sintassi:** `proc Nome(parametro: tipo = valore) { istruzioni }`

```text
proc Saluta(nome: text, volte: int = 1)
{
    for i in 1..volte { out "Ciao {nome}"; }
}

proc Main()
{
    Saluta("Anna");
    Saluta("Luca", 2);
}
```

### `func`: Funzione

Come proc, ma restituisce un valore con 'ret'. Il tipo restituito si scrive dopo i parametri.

**Sintassi:** `func Nome(parametro: tipo): tipo { ret valore; }`

```text
func Ivato(prezzo: dec, aliquota: dec = 22): dec
{
    ret prezzo * (1 + aliquota / 100);
}

proc Main()
{
    out Ivato(100), Ivato(100, 10);
}
```

### `using`: Namespace .NET

Rende disponibili i tipi di un namespace .NET in tutto il progetto. Va scritto fuori dalle procedure.

**Sintassi:** `using Namespace;`

```text
using System.Text.Json;

proc Main()
{
    out JsonSerializer.Serialize(new { Nome = "Rossi", Fido = 10 });
}
```

## Macro e C#

### `mac`: Macro

Un pezzo di codice con parametri che viene copiato, con i valori sostituiti, dove lo richiami con 'use'. Può generare tabelle, campi, funzioni o istruzioni. Scrivi T per usare il parametro da solo e $T per unirlo a un nome o inserirlo in un testo. Vale anche nei blocchi cs.

**Sintassi:** `mac Nome(A, B) { codice }`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

mac Audit(T)
{
    ext T
    {
        ModificatoIl: dt?;
        on upd { ModificatoIl = dt.Now; }
    }

    proc Elenca$T() { each r in T { out "$T", r.Id, r.ModificatoIl; } }
}

use Audit(Cliente);

proc Main()
{
    ins Cliente { Nome = "Rossi" };
    ElencaCliente();
}
```

### `use`: Richiamare una macro

Espande una macro nel punto in cui la scrivi. Funziona fuori dalle procedure, dentro le tabelle e tra le istruzioni.

**Sintassi:** `use Macro(valore, ...);`

```text
mac Scambia(a, b)
{
    { var tmp = a; a = b; b = tmp; }
}

proc Main()
{
    var x = 1;
    var y = 2;
    use Scambia(x, y);
    out x, y;
}
```

### `cs`: Blocco C#

Inserisce C# puro. Tra le istruzioni vede le variabili locali; fuori dalle procedure definisce classi; dentro una tabella aggiunge membri.

**Sintassi:** `cs { codice C# }`

```text
cs
{
    public static class Strumenti
    {
        public static int Doppio(int n) => n * 2;
    }
}

proc Main()
{
    var n = 5;
    cs
    {
        var q = from i in Enumerable.Range(1, n) where i % 2 == 0 select i;
        Console.WriteLine($"Pari: {q.Count()}");
    }
    out Strumenti.Doppio(n);
}
```

## Campi

### `key`: Chiave

Indica il campo chiave della tabella. Senza, la chiave è Id: int auto.

**Sintassi:** `key Campo: tipo;`

```text
tbl Prodotto
{
    key Codice: text[10];
    Prezzo: dec;
}

proc Main()
{
    ins Prodotto { Codice = "V01", Prezzo = 0.15 };
    out Prodotto.All.Single(p => p.Codice == "V01").Prezzo;
}
```

### `auto`: Numero progressivo

Fa assegnare al database il valore della chiave. Vale per chiavi int o long.

**Sintassi:** `key Campo: int auto;`

```text
tbl Fattura
{
    key Numero: int auto;
    Totale: dec;
}

proc Main()
{
    var f = ins Fattura { Totale = 50 };
    out "Fattura numero {f.Numero}";
}
```

### `req`: Campo obbligatorio

Impedisce di salvare la riga se il campo è vuoto. Vale per testi, date, collegamenti e tipi con '?'.

**Sintassi:** `Campo: tipo req;`

```text
tbl Contatto
{
    Nome: text[50] req;
    Eta: int? req;
}

proc Main()
{
    try { ins Contatto { Nome = "Anna" }; }
    catch (e) { out e.Message; }
}
```

### `uniq`: Valore unico

Impedisce che due righe abbiano lo stesso valore nel campo.

**Sintassi:** `Campo: tipo uniq;`

```text
tbl Utente
{
    Email: text[200] req uniq;
}

proc Main()
{
    ins Utente { Email = "a@example.com" };
    try { ins Utente { Email = "a@example.com" }; }
    catch (e) { out e.Message; }
}
```

### `on`: Eventi della tabella

Esegue istruzioni prima di inserire (ins), modificare (upd) o eliminare (del) una riga. Un 'err' nell'evento blocca l'operazione. Puoi scrivere più blocchi per lo stesso evento.

**Sintassi:** `on ins { istruzioni }`

```text
tbl Conto
{
    Saldo: dec;
    on ins { if (Saldo < 0) err "Il saldo iniziale non può essere negativo"; }
    on del { if (Saldo != 0) err "Il conto non è vuoto"; }
}

proc Main()
{
    var c = ins Conto { Saldo = 10 };
    try { del c; }
    catch (e) { out e.Message; }
}
```

## Dati

### `ins`: Inserire una riga

Crea e salva una riga. È anche un'espressione: restituisce la riga salvata, con la chiave assegnata.

**Sintassi:** `ins Tabella { Campo = valore, ... };`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    ins Cliente { Nome = "Rossi", Fido = 2000 };
    var b = ins Cliente { Nome = "Bianchi" };
    out b.Id;
}
```

### `each`: Scorrere righe o elenchi

Esegue il blocco per ogni riga di una tabella o per ogni elemento di un elenco .NET. Serve solo a leggere: per modificare le righe usa 'upd'.

**Sintassi:** `each x in Tabella where condizione by campo { istruzioni }`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    ins Cliente { Nome = "Rossi" };
    each c in Cliente where c.Fido > 500 by c.Nome { out c.Nome; }
    each n in new[] { 3, 1, 2 } by n { out n; }
}
```

### `upd`: Modificare righe

Esegue il blocco per ogni riga trovata e salva le modifiche in un'unica transazione: se qualcosa va storto non cambia nulla.

**Sintassi:** `upd x in Tabella where condizione { x.Campo = valore; }`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    ins Cliente { Nome = "Rossi", Fido = 2000 };
    upd c in Cliente where c.Fido > 1000 { c.Fido *= 1.1; }
    each c in Cliente { out c.Nome, c.Fido; }
}
```

### `del`: Eliminare righe

Elimina le righe che rispettano la condizione, oppure una riga già letta. Senza condizione svuota la tabella. Una riga collegata ad altre non viene eliminata.

**Sintassi:** `del x in Tabella where condizione;   del riga;`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    var r = ins Cliente { Nome = "Rossi" };
    ins Cliente { Nome = "Bianchi", Fido = 0 };
    del c in Cliente where c.Fido == 0;
    del r;
    out Cliente.All.Count();
}
```

### `save`: Salvare una riga

Salva le modifiche fatte a una singola riga.

**Sintassi:** `save riga;`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    var c = ins Cliente { Nome = "Rossi" };
    c.Fido = 3000;
    save c;
}
```

### `where`: Filtro

Condizione che le righe devono rispettare, in each, upd e del. Può attraversare i collegamenti, ad esempio o.Cliente.Nome.

**Sintassi:** `where condizione`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    ins Cliente { Nome = "Rossi" };
    each c in Cliente where c.Fido >= 1000 && c.Nome.StartsWith("R") { out c.Nome; }
}
```

### `by`: Ordinamento

Ordina il risultato per uno o più valori. 'desc' inverte l'ordine del valore che lo precede.

**Sintassi:** `by campo desc, altroCampo`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    ins Cliente { Nome = "Rossi", Fido = 5 };
    ins Cliente { Nome = "Bianchi", Fido = 9 };
    each c in Cliente by c.Fido desc, c.Nome { out c.Nome; }
}
```

### `desc`: Ordine decrescente

Si scrive dopo un valore di 'by' per ordinare dal più grande al più piccolo.

**Sintassi:** `by campo desc`

```text
proc Main()
{
    each n in new[] { 1, 3, 2 } by n desc { out n; }
}
```

### `tx`: Transazione

Le operazioni nel blocco vengono confermate tutte insieme alla fine. Un errore le annulla tutte, anche se catturato dentro il blocco.

**Sintassi:** `tx { istruzioni }`

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
}

proc Main()
{
    try
    {
        tx
        {
            ins Cliente { Nome = "Rossi" };
            err "Ripensamento";
        }
    }
    catch (e) { out e.Message, Cliente.All.Count(); }
}
```

## Istruzioni

### `var`: Variabile

Dichiara una variabile. Il tipo si ricava dal valore, oppure si indica dopo i due punti.

**Sintassi:** `var nome = valore;   var nome: tipo = valore;`

```text
proc Main()
{
    var conta = 0;
    var nota: text? = null;
    var nomi: List<text> = ["Anna", "Luca"];
    conta += nomi.Count;
    out conta, nota ?? "nessuna nota";
}
```

### `if`: Condizione

Esegue un blocco solo se la condizione è vera. Le parentesi sono facoltative quando usi le graffe.

**Sintassi:** `if condizione { ... } else { ... }`

```text
proc Main()
{
    var n = 7;
    if n > 10 { out "grande"; }
    else if n > 5 { out "medio"; }
    else { out "piccolo"; }
    if (n == 7) out "sette";
}
```

### `else`: Altrimenti

Blocco eseguito quando la condizione di 'if' è falsa.

**Sintassi:** `if condizione { ... } else { ... }`

```text
proc Main()
{
    if dt.Now.Hour < 12 { out "Buongiorno"; }
    else { out "Buon pomeriggio"; }
}
```

### `while`: Ripeti finché

Ripete il blocco finché la condizione resta vera.

**Sintassi:** `while condizione { istruzioni }`

```text
proc Main()
{
    var n = 1;
    while n < 100 { n *= 2; }
    out n;
}
```

### `for`: Contatore

Ripete il blocco con un contatore che va dal primo all'ultimo valore, compresi.

**Sintassi:** `for i in primo..ultimo { istruzioni }`

```text
proc Main()
{
    var somma = 0;
    for i in 1..10 { somma += i; }
    out somma;
}
```

### `in`: In

Separa la variabile da ciò che scorre in each, for, upd e del.

**Sintassi:** `each x in elenco   for i in 1..10`

```text
proc Main()
{
    each p in "uno due".Split(' ') { out p; }
}
```

### `ret`: Restituire un valore

Termina la procedura o la funzione; nelle funzioni indica il valore restituito. Dentro upd e tx conferma prima le modifiche.

**Sintassi:** `ret valore;   ret;`

```text
func Segno(n: int): text
{
    if (n < 0) ret "negativo";
    ret "positivo o zero";
}

proc Main()
{
    out Segno(-3);
}
```

### `brk`: Uscire dal ciclo

Interrompe il ciclo più interno.

**Sintassi:** `brk;`

```text
proc Main()
{
    for i in 1..100 { if (i * i > 50) brk; out i; }
}
```

### `next`: Passare al giro successivo

Salta il resto del blocco e passa all'elemento successivo del ciclo.

**Sintassi:** `next;`

```text
proc Main()
{
    for i in 1..5 { if (i == 3) next; out i; }
}
```

### `try`: Gestire gli errori

Esegue un blocco e, se si verifica un errore, passa a 'catch'.

**Sintassi:** `try { ... } catch (e) { ... }`

```text
proc Main()
{
    try { out num("abc"); }
    catch (e) { out "Errore: {e.Message}"; }
}
```

### `catch`: Catturare un errore

Segue 'try'. La variabile tra parentesi, facoltativa, contiene l'errore: e.Message ne è la descrizione.

**Sintassi:** `try { ... } catch (e) { ... }`

```text
proc Main()
{
    try { err "Qualcosa non va"; }
    catch { out "Continuo lo stesso"; }
}
```

### `out`: Scrivere a video

Scrive una riga. Più valori separati da virgola vengono divisi da uno spazio.

**Sintassi:** `out valore, valore;`

```text
proc Main()
{
    out "Ciao";
    out "Oggi è", dt.Today.DayOfWeek;
    out;
}
```

### `err`: Segnalare un errore

Interrompe con un messaggio. Se nessuno lo cattura il programma termina mostrandolo; in un evento di tabella blocca il salvataggio.

**Sintassi:** `err messaggio;`

```text
proc Preleva(importo: dec)
{
    if (importo <= 0) err "Importo non valido: {importo}";
    out "Prelevati", importo;
}

proc Main()
{
    try { Preleva(-5); }
    catch (e) { out e.Message; }
}
```

## Valori

### `true`: Vero

Valore bool vero.

**Sintassi:** `true`

```text
proc Main()
{
    var ok = true;
    if ok { out "ok"; }
}
```

### `false`: Falso

Valore bool falso.

**Sintassi:** `false`

```text
proc Main()
{
    var fatto = false;
    if !fatto { out "da fare"; }
}
```

### `null`: Valore vuoto

Assenza di valore, ammessa solo nei tipi con '?'.

**Sintassi:** `null`

```text
proc Main()
{
    var nota: text? = null;
    out nota == null;
}
```

### `new`: Creare un oggetto .NET

Crea un oggetto di una classe .NET. Per le righe di tabella usa 'ins', che le salva.

**Sintassi:** `new Classe(valori)`

```text
proc Main()
{
    var voti = new Dictionary<text, int> { ["Anna"] = 9 };
    out voti["Anna"];
}
```
