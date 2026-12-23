# Macro#

Linguaggio macro ad alto livello che viene tradotto in C# e compilato in .NET 10, con un'estensione per Visual Studio 2026 e un IDE leggero (WPF, AvalonDock, AvalonEdit).

```text
tbl Cliente
{
    Nome: text[100] req;
    Fido: dec = 1000;
    on ins { if (Fido > 50000) err "Fido troppo alto per {Nome}"; }
}

proc Main()
{
    ins Cliente { Nome = "Rossi", Fido = 2000 };
    upd c in Cliente where c.Fido > 1000 { c.Fido *= 1.1; }
    each c in Cliente by c.Fido desc { out c.Nome, c.Fido; }
}
```

![IDE di Macro#](docs/ide.png)

## Per iniziare

Servono Windows e .NET SDK 10.

```powershell
.\build.ps1
.\dist\MacroSharp.Ide.exe
```

Un progetto già pronto è in `esempi/Gestionale`. La [guida completa](docs/guida.md), con un esempio per ogni parola chiave, si apre nell'IDE con F1.

## Visual Studio 2026

`build.ps1` crea anche `dist\MacroSharp.VisualStudio.vsix`. Chiudi Visual Studio e apri il file per installare l'estensione, che aggiunge:

- colori, IntelliSense, errori in tempo reale e F12 nei file `.mcs`;
- breakpoint, esecuzione passo passo e variabili, direttamente nel sorgente Macro#;
- i modelli "Applicazione console Macro#", "Gestionale Macro# con database" e "File Macro#";
- la guida con F1 sulla parola sotto il cursore.

I nuovi progetti usano l'SDK che l'estensione copia in `%USERPROFILE%\.macrosharp\sdk`. Visual Studio 2022 non è supportato perché i progetti usano .NET 10.

## Usare una libreria C#

Aggiungi il riferimento al progetto o alla DLL, come in un progetto C#, e scrivi `using NomeLibreria;` nel file `.mcs`. Compila una volta perché l'IntelliSense la riconosca.

## Parole chiave

| Gruppo | Parole |
|---|---|
| Oggetti | `tbl` tabella, `ext` estendi tabella, `proc` procedura, `func` funzione, `using` namespace |
| Macro e C# | `mac` definisci, `use` richiama, `cs { }` C# puro |
| Campi | `key`, `auto`, `req` obbligatorio, `uniq` unico, `on` evento |
| Dati | `ins`, `upd`, `del`, `save`, `each`, `where`, `by`, `desc`, `tx` transazione |
| Istruzioni | `var`, `if`, `else`, `while`, `for`, `in`, `ret`, `brk`, `next`, `try`, `catch`, `out`, `err` |
| Tipi | `int`, `long`, `dec`, `dbl`, `bool`, `text`, `date`, `dt` |

Per cambiarne una basta modificare `src/MacroSharp.Compiler/Keywords.cs`: compilatore e colori dell'editor la leggono da lì. Vanno poi aggiornati gli esempi in `Help.cs`, i modelli di progetto e la grammatica in `src/MacroSharp.VisualStudio/Grammars`.

## Tasti dell'IDE

F1 guida, F5 avvia, Maiusc+F5 arresta, Ctrl+Maiusc+B compila, Ctrl+Spazio completa, F12 definizione, Ctrl+F trova.

## Struttura

| Cartella | Contenuto |
|---|---|
| `src/MacroSharp.Compiler` | Compilatore `msc` e testi della guida |
| `src/MacroSharp.Runtime` | Tabelle, transazioni ed eventi su EF Core e SQLite |
| `src/MacroSharp.Language` | IntelliSense ed errori in tempo reale, con Roslyn |
| `src/MacroSharp.Ide` | IDE |
| `src/MacroSharp.Server` | Server di linguaggio (LSP) usato dall'estensione |
| `src/MacroSharp.VisualStudio` | Estensione per Visual Studio 2026 |
| `src/MacroSharp.Templates` | Modelli di progetto |
| `sdk` | Integrazione con MSBuild |

I test usano l'SDK in `dist`: prima di `dotnet test tests/MacroSharp.Tests` lancia `build.ps1`.

## Limiti attuali

- Solo applicazioni console: maschere e report non ci sono ancora.
- L'IDE leggero non ha un debugger: per quello serve l'estensione di Visual Studio.
- Il database è SQLite, nel file `dati.db` accanto al programma. La variabile d'ambiente `MACROSHARP_DB` indica un altro file.
- I campi nuovi si aggiungono da soli; quelli tolti o con tipo cambiato restano com'erano nel database.
