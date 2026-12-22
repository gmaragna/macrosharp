using MacroSharp.Compiler;

namespace MacroSharp.Tests;

public class CompilerTests
{
    static CompileResult Go(string src) => Compilation.Compile([("a.mcs", src)]);

    static string Ok(string src)
    {
        var r = Go(src);
        Assert.Empty(r.Diagnostics);
        return r.Code;
    }

    [Theory]
    [InlineData("proc Main() {\n  out 1\n}", "MS0201", 2)]
    [InlineData("proc Main() { }\ntbl A { X: boh; }", "MS0306", 2)]
    [InlineData("proc Main() { }\ntbl A { X: int req; }", "MS0307", 2)]
    [InlineData("proc Main() { }\ntbl A { X: int; X: text; }", "MS0305", 2)]
    [InlineData("proc Main() { }\ntbl A { P: B; }\ntbl B { Q: A; }", "MS0308", 3)]
    [InlineData("proc Main() {\n  use Boh(1);\n}", "MS0103", 2)]
    [InlineData("mac M(a) { use M(a); }\nproc Main() { use M(1); }", "MS0106", 1)]
    [InlineData("mac M(a, b) { }\nproc Main() { use M(1); }", "MS0104", 2)]
    [InlineData("proc Main() {\n  upd c in Boh { }\n}", "MS0302", 2)]
    [InlineData("proc Main() { ret 1; }", "MS0205", 1)]
    [InlineData("proc Main() {\n  out \"ciao;\n}", "MS0003", 2)]
    [InlineData("proc Main() { if (true) {\n", "MS0006", 1)]
    [InlineData("func F(): int { ret 1; }", "MS0303", 1)]
    [InlineData("boh", "MS0204", 1)]
    public void Errori(string src, string code, int line)
    {
        var d = Assert.Single(Go(src).Diagnostics);
        Assert.Equal((code, line), (d.Code, d.Line));
    }

    [Fact]
    public void PiuErroriInRoutineDiverse() =>
        Assert.Equal([1, 2], Go("proc A() { ret 1; }\nproc Main() { ret 2; }").Diagnostics.Select(d => d.Line));

    [Fact]
    public void DecimaliAncheNelleStringhe()
    {
        var c = Ok("proc Main() { out 1.5, 2, \"{3.5 * 2:0.0} {{x}}\"; }");
        Assert.Contains("1.5m", c);
        Assert.Contains("$\"{3.5m * 2:0.0} {{x}}\"", c);
    }

    [Fact]
    public void MacroSostituisceNomiTestiEBlocchiCs()
    {
        var c = Ok("mac M(T) { proc Fai$T() { out \"$T\", T; cs { var x = \"$T\"; } } } use M(Uno);\nproc Main() { FaiUno(); }");
        Assert.Contains("void FaiUno()", c);
        Assert.Contains("\"Uno\", Uno", c);
        Assert.Contains("var x = \"Uno\";", c);
    }

    [Fact]
    public void BloccoCsIgnoraGraffeInStringheECommenti() =>
        Assert.Contains("after()", Ok("proc Main() { cs { var a = \"}\"; /* } */ var b = '}'; var d = $\"{a + \"}\"}\"; } after(); }"));
}
