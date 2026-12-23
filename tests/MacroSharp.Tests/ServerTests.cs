using System.IO.Pipelines;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MacroSharp.Compiler;
using MacroSharp.Server;

namespace MacroSharp.Tests;

/// <summary>Parlano con il server come fa Visual Studio.</summary>
public sealed class ServerTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("macrosharp").FullName;
    readonly Pipe _in = new(), _out = new();
    readonly Stream _write, _read;
    readonly Task _server;
    readonly string _file;
    int _id;

    public ServerTests()
    {
        File.WriteAllText(Path.Combine(_dir, "p.csproj"), "<Project />");
        _file = Path.Combine(_dir, "Main.mcs");
        _write = _in.Writer.AsStream();
        _read = _out.Reader.AsStream();
        _server = Task.Run(() => new LspServer(_in.Reader.AsStream(), _out.Writer.AsStream(), EndToEnd.Sdk()).Run());
    }

    public void Dispose()
    {
        Send("exit", new JsonObject(), false);
        Assert.True(_server.Wait(10_000));
        Directory.Delete(_dir, true);
    }

    void Send(string method, JsonObject p, bool request)
    {
        var msg = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = p };
        if (request) msg["id"] = ++_id;
        var body = Encoding.UTF8.GetBytes(msg.ToJsonString());
        _write.Write([.. Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n"), .. body]);
        _write.Flush();
    }

    JsonNode Receive(Func<JsonNode, bool> wanted)
    {
        var t = Task.Run(() =>
        {
            while (true)
            {
                var head = new StringBuilder();
                while (!head.ToString().EndsWith("\r\n\r\n")) head.Append((char)_read.ReadByte());
                var body = new byte[int.Parse(Regex.Match(head.ToString(), @"\d+").Value)];
                _read.ReadExactly(body);
                var msg = JsonNode.Parse(body)!;
                if (wanted(msg)) return msg;
            }
        });
        Assert.True(t.Wait(30_000), "Il server non risponde");
        return t.Result;
    }

    JsonNode Ask(string method, JsonObject p) { Send(method, p, true); int id = _id; return Receive(m => (int?)m["id"] == id); }

    // Visual Studio scrive gli URI con i due punti codificati e può cambiare le maiuscole.
    JsonObject Doc() => new() { ["uri"] = new Uri(_file).AbsoluteUri.Replace(":/", "%3A/").Replace("file%3A", "file:").Replace("Main.mcs", "main.mcs") };

    JsonObject At(string text, char marker = '|')
    {
        var before = text[..text.IndexOf(marker)];
        return new() { ["textDocument"] = Doc(), ["position"] = new JsonObject { ["line"] = before.Count(c => c == '\n'), ["character"] = before.Length - before.LastIndexOf('\n') - 1 } };
    }

    void Open(string text)
    {
        File.WriteAllText(_file, text);
        var d = Doc();
        d["languageId"] = "MacroSharp"; d["version"] = 1; d["text"] = text;
        Send("textDocument/didOpen", new() { ["textDocument"] = d }, false);
    }

    void Change(string text) =>
        Send("textDocument/didChange", new() { ["textDocument"] = Doc(), ["contentChanges"] = new JsonArray(new JsonObject { ["text"] = text }) }, false);

    JsonArray Errors() => Receive(m => (string?)m["method"] == "textDocument/publishDiagnostics")["params"]!["diagnostics"]!.AsArray();

    const string Source = "tbl Cliente { Nome: text; }\r\nproc Saluta(chi: text) { out chi; }\r\nproc Main()\r\n{\r\n    each c in Cliente { out c.|Nome; }\r\n    Salu~ta(\"a\");\r\n}\r\n";
    static string Clean(string s) => s.Replace("|", "").Replace("~", "");

    [Fact]
    public void CompletaDescriveETrovaLaDefinizione()
    {
        Assert.NotNull(Ask("initialize", [])["result"]!["capabilities"]!["completionProvider"]);
        Open(Clean(Source));
        var items = Ask("textDocument/completion", At(Source.Replace("~", "")))["result"]!["items"]!.AsArray();
        Assert.Contains("Nome", items.Select(i => (string)i!["label"]!));

        var here = At(Source.Replace("|", ""), '~');
        Assert.Contains("Saluta", (string)Ask("textDocument/hover", (JsonObject)here.DeepClone())["result"]!["contents"]!["value"]!);
        var def = Ask("textDocument/definition", here)["result"]!;
        Assert.Equal(1, (int)def["range"]!["start"]!["line"]!);
    }

    [Fact]
    public void GliErroriCompaionoESpariscono()
    {
        Ask("initialize", []);
        Open("proc Main()\n{\n    out sconosciuto;\n}\n");
        var e = Assert.Single(Errors())!;
        Assert.Equal(2, (int)e["range"]!["start"]!["line"]!);
        Assert.Equal(4, (int)e["range"]!["start"]!["character"]!);
        Change("proc Main()\n{\n    out 1;\n}\n");
        Assert.Empty(Errors());
    }

    [Fact]
    public void UnMetodoSconosciutoRispondeConErrore() =>
        Assert.Equal(-32601, (int)Ask("textDocument/nonEsiste", [])["error"]!["code"]!);
}

public sealed class EstensioneTests
{
    static string Root => Path.GetFullPath(Path.Combine(EndToEnd.Sdk(), "..", ".."));

    [Fact]
    public void LaGrammaticaConosceTutteLeParole()
    {
        var g = File.ReadAllText(Path.Combine(Root, "src", "MacroSharp.VisualStudio", "Grammars", "macrosharp.tmLanguage.json"));
        var words = Regex.Matches(g, @"\((\w+(?:\|\w+)+)\)").SelectMany(m => m.Groups[1].Value.Split('|')).ToHashSet();
        Assert.Empty(Kw.All.Concat(Kw.Types.Keys).Except(words));
    }

    [Fact]
    public void OgniParolaHaLaSuaAncoraNellaGuida()
    {
        var html = Help.Html();
        foreach (var w in Kw.All.Concat(Kw.Types.Keys).Append("num")) Assert.Contains($"id=\"{w}\"", html);
    }

    [Theory]
    [InlineData("console")]
    [InlineData("gestionale")]
    [InlineData("file")]
    public void IModelliCompilanoSenzaErrori(string model)
    {
        var dir = Path.Combine(Root, "src", "MacroSharp.Templates", "content", model);
        var r = Compilation.Compile(Directory.GetFiles(dir, "*.mcs").Select(f => (f, File.ReadAllText(f))));
        Assert.True(r.Diagnostics.Count == 0 || model == "file" && r.Diagnostics.All(d => d.Message.Contains("Main")), string.Join("\n", r.Diagnostics));
    }
}
