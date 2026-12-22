using MacroSharp.Compiler;
using MacroSharp.Language;

namespace MacroSharp.Tests;

public sealed class LanguageTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("macrosharp").FullName;
    readonly LanguageService _svc;

    public LanguageTests() => _svc = new(_dir, EndToEnd.Sdk());
    public void Dispose() => Directory.Delete(_dir, true);

    const string Tables = "tbl Cliente { Nome: text; Fido: dec; }\nmac Audit(T) { }\nproc Saluta(chi: text) { }\n";

    (Dictionary<string, string> Open, string File, int Offset) At(string src)
    {
        var f = Path.Combine(_dir, "a.mcs");
        int i = src.IndexOf('|');
        src = src.Remove(i, 1);
        File.WriteAllText(f, src);
        return (new() { [f] = src }, f, i);
    }

    List<string> Complete(string src) { var (o, f, i) = At(src); return _svc.Complete(o, f, i).Select(c => c.Text).ToList(); }

    [Theory]
    [InlineData("proc Main() { each c in Cliente { out c.| } }", "Fido")]
    [InlineData("proc Main() { each c in Cliente where c.| }", "Nome")]
    [InlineData("proc Main() { each c in Cliente { if (c.|) } }", "Fido")]
    [InlineData("proc Main() { var s = \"a\"; out s.To| }", "ToUpper")]
    [InlineData("proc Main() { out Cliente.|\n var x = 1; }", "All")]
    [InlineData("proc Main() { out Cliente.All.| }", "Count")]
    [InlineData("proc Main() { var totale = 1; | }", "totale")]
    [InlineData("proc Main() { S| }", "Saluta")]
    [InlineData("proc Main() { | }", "each")]
    [InlineData("proc Main() { }\nuse |", "Audit")]
    [InlineData("proc Main() { }\nproc X(a: |) { }", "Cliente")]
    [InlineData("proc Main() { }\ntbl Y { a: | }", "dec")]
    public void Completa(string src, string expected) => Assert.Contains(expected, Complete(Tables + src));

    [Fact]
    public void NienteNeiTestiENeiCommenti()
    {
        Assert.Empty(Complete("proc Main() { out \"cia|\"; }"));
        Assert.Empty(Complete("// comm|\nproc Main() { }"));
    }

    [Fact]
    public void DescrizioneEDefinizione()
    {
        var (o, f, i) = At(Tables + "proc Main() {\n each c in Cliente { out c.Fi|do; }\n}");
        var h = _svc.Info(o, f, i);
        Assert.Equal(("Cliente.Fido: dec", 1), (h!.Text, h.Line));
        (o, f, i) = At(Tables + "proc Main() {\n Sal|uta(\"x\");\n}");
        Assert.Equal(3, _svc.Info(o, f, i)!.Line);
    }

    [Fact]
    public void ErroriMentreScrivi()
    {
        var (o, _, _) = At("proc Main() {\n out boh;\n}|");
        Assert.Equal(("CS0103", 2), _svc.Analyze(o) is [var d] ? (d.Code, d.Line) : default);
    }

    [Fact]
    public void OgniKeywordHaUnaGuida() => Assert.All(Kw.All, k => Assert.Contains(Help.Topics, t => t.Word == k));

    [Fact]
    public void GliEsempiDellaGuidaCompilano()
    {
        var errors = Help.Topics.SelectMany(t => { var (o, _, _) = At(t.Example + "|"); return _svc.Analyze(o).Select(d => $"{t.Word}: {d}"); });
        Assert.Empty(errors);
    }
}
