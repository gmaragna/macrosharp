using System.Diagnostics;
using System.Text;

namespace MacroSharp.Tests;

/// <summary>Compilano ed eseguono programmi veri con l'SDK in dist\sdk: prima va lanciato build.ps1.</summary>
public abstract class EndToEnd : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("macrosharp").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    public static string Sdk()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "MacroSharp.sln"))) d = d.Parent;
        return Path.Combine(d!.FullName, "dist", "sdk") + Path.DirectorySeparatorChar;
    }

    (int Code, string Text) Exec(string file, string args)
    {
        var psi = new ProcessStartInfo(file, args) { WorkingDirectory = _dir, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync();
        var o = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, (o + err.Result).Replace("\r", "").Trim());
    }

    protected (int Code, string Text) Build(string src)
    {
        File.WriteAllText(Path.Combine(_dir, "p.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><Import Project=\"{Sdk()}MacroSharp.targets\" /></Project>");
        File.WriteAllText(Path.Combine(_dir, "a.mcs"), src);
        return Exec("dotnet", "build -nologo -v q --disable-build-servers");
    }

    protected string Run(string src)
    {
        var b = Build(src);
        Assert.True(b.Code == 0, b.Text);
        return Exec(Path.Combine(_dir, "bin", "Debug", "net10.0", "p.exe"), "").Text;
    }
}

public sealed class RigheTests : EndToEnd
{
    [Fact]
    public void ErroreCSharpSullaRigaSorgente()
    {
        var b = Build("proc Main()\n{\n    var x = 1;\n    x = sconosciuto;\n}\n");
        Assert.NotEqual(0, b.Code);
        Assert.Contains("a.mcs(4,", b.Text);
        Assert.Contains("CS0103", b.Text);
    }
}

public sealed class TransazioniTests : EndToEnd
{
    [Fact]
    public void TransazioniEControlli()
    {
        var text = Run("""
            tbl A { Nome: text[5] req uniq; N: int; on ins { if (N == 99) err "no99"; } }
            tbl B { Rif: A req; Alt: A; }
            proc Prova(nome: text, n: int) { try { ins A { Nome = nome, N = n }; out "ok", nome; } catch (e) { out "KO", e.Message; } }
            func Esce(): int { upd a in A { a.N = 50; ret a.N; } ret 0; }
            proc Annulla() { tx { ins A { Nome = "tmp" }; err "stop"; } }
            proc Main()
            {
                Prova("uno", 1); Prova("uno", 1); Prova("", 1); Prova("lungoo", 1); Prova("x", 99); Prova("due", 2);
                out Esce(), A.All.Count(a => a.N == 50);
                try { Annulla(); } catch (e) { out e.Message; }
                out A.All.Count();
                for i in 1..3 { tx { ins A { Nome = "g{i}" }; if (i == 2) brk; } }
                out A.All.Count();
                try { tx { try { ins A { Nome = "uno" }; } catch { } ins A { Nome = "zzz" }; } } catch (e) { out e.Message; }
                out A.All.Count();
                each a in A where a.Nome == "due" { ins B { Rif = a }; }
                try { del a in A where a.Nome == "due"; } catch (e) { out e.Message; }
                out A.All.Count(), B.All.Count();
                del b in B; del a in A where a.Nome == "due";
                out A.All.Count(), B.All.Count();
                var s = A.All.First(a => a.Nome == "uno"); s.N = 7; save s;
                out A.All.Count(a => a.N == 7);
                try { each a in A { a.N = 8; } } catch (e) { out e.Message; }
                out A.All.Count(a => a.N == 8);
            }
            """);
        Assert.Equal("""
            ok uno
            KO Salvataggio non riuscito: valore già presente in A.Nome
            KO A: il campo Nome è obbligatorio
            KO A: il campo Nome supera 5 caratteri
            KO no99
            ok due
            50 1
            stop
            2
            4
            Transazione annullata da un errore precedente
            4
            Salvataggio non riuscito: la riga è collegata ad altre righe, oppure punta a una riga che non esiste
            4 1
            3 0
            1
            A: riga modificata ma non salvata. Usa 'upd' al posto di 'each', oppure 'save'
            0
            """.Replace("\r", ""), text);
    }
}

public sealed class StrutturaTests : EndToEnd
{
    [Fact]
    public void NuoviCampiSenzaPerdereDati()
    {
        Assert.Equal("1", Run("tbl A { Nome: text; }\nproc Main() { ins A { Nome = \"x\" }; out A.All.Count(); }"));
        Assert.Equal("x 0 True 0", Run("tbl A { Nome: text; P: dec; D: date?; }\ntbl C { V: A; }\nproc Main() { each a in A { out a.Nome, (int)a.P, a.D == null, C.All.Count(); } }"));
    }
}
