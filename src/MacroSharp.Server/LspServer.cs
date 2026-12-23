using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MacroSharp.Compiler;
using MacroSharp.Language;

namespace MacroSharp.Server;

/// <summary>Espone LanguageService agli editor tramite Language Server Protocol.</summary>
public sealed class LspServer(Stream input, Stream output, string sdkDir)
{
    const int MethodNotFound = -32601, InternalError = -32603;

    sealed class Project(string dir, string sdk)
    {
        public string Dir { get; } = dir;
        public LanguageService Language { get; } = new(dir, sdk);
        /// <summary>File con errori mostrati, da ripulire quando gli errori spariscono.</summary>
        public HashSet<string> Reported { get; } = new(StringComparer.OrdinalIgnoreCase);
        public CancellationTokenSource? Pending { get; set; }
    }

    readonly Dictionary<string, Project> _projects = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> _open = new(StringComparer.OrdinalIgnoreCase);
    readonly Lock _write = new();

    public void Run()
    {
        while (Read() is { } msg)
        {
            var method = (string?)msg["method"];
            var id = msg["id"]?.DeepClone();
            if (method == "exit") return;
            if (method == null) continue;
            try
            {
                var (known, result) = Handle(method, msg["params"]);
                if (id == null) continue;
                if (known) Send(new() { ["id"] = id, ["result"] = result });
                else Fail(id, MethodNotFound, $"Metodo '{method}' non gestito");
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                if (id != null) Fail(id, InternalError, e.Message);
            }
        }
    }

    (bool Known, JsonNode? Result) Handle(string method, JsonNode? p)
    {
        switch (method)
        {
            case "initialize":
                return (true, new JsonObject
                {
                    ["capabilities"] = new JsonObject
                    {
                        ["textDocumentSync"] = new JsonObject { ["openClose"] = true, ["change"] = 1, ["save"] = new JsonObject { ["includeText"] = false } },
                        ["completionProvider"] = new JsonObject { ["triggerCharacters"] = new JsonArray(".", ":") },
                        ["hoverProvider"] = true,
                        ["definitionProvider"] = true
                    },
                    ["serverInfo"] = new JsonObject { ["name"] = "Macro#" }
                });
            case "shutdown": return (true, null);
            case "textDocument/didOpen": Update(p!, (string)p!["textDocument"]!["text"]!); return (true, null);
            case "textDocument/didChange": Update(p!, (string)p!["contentChanges"]!.AsArray()[^1]!["text"]!); return (true, null);
            case "textDocument/didSave": Schedule(FileOf(p!)); return (true, null);
            case "textDocument/didClose":
                var closed = FileOf(p!);
                _open.Remove(closed);
                Schedule(closed);
                return (true, null);
            case "textDocument/completion": return (true, Complete(p!));
            case "textDocument/hover": return (true, Hover(p!));
            case "textDocument/definition": return (true, Definition(p!));
            // Le notifiche sconosciute si ignorano; le richieste ricevono un errore.
            default: return (false, null);
        }
    }

    void Update(JsonNode p, string text)
    {
        var file = FileOf(p);
        _open[file] = text;
        Schedule(file);
    }

    JsonNode? Complete(JsonNode p)
    {
        var (file, text, offset) = Position(p);
        var items = ProjectOf(file).Language.Complete(Snapshot(), file, offset).Select(c => (JsonNode)new JsonObject
        {
            ["label"] = c.Text,
            ["kind"] = c.Kind switch
            {
                CompletionKind.Local => 6, CompletionKind.Member => 10, CompletionKind.Routine => 3, CompletionKind.Table => 22,
                CompletionKind.Macro => 15, CompletionKind.Keyword => 14, _ => 7
            },
            ["documentation"] = c.Description
        }).ToArray();
        return new JsonObject { ["isIncomplete"] = false, ["items"] = new JsonArray(items) };
    }

    JsonNode? Hover(JsonNode p)
    {
        var (file, _, offset) = Position(p);
        return ProjectOf(file).Language.Info(Snapshot(), file, offset) is { } i
            ? new JsonObject { ["contents"] = new JsonObject { ["kind"] = "plaintext", ["value"] = i.Text } } : null;
    }

    JsonNode? Definition(JsonNode p)
    {
        var (file, _, offset) = Position(p);
        return ProjectOf(file).Language.Info(Snapshot(), file, offset) is { File: { } target } i
            ? new JsonObject { ["uri"] = UriOf(target), ["range"] = Range(i.Line - 1, 0, 0) } : null;
    }

    /// <summary>Analizza il progetto quando l'utente smette per un attimo di scrivere.</summary>
    void Schedule(string file)
    {
        var project = ProjectOf(file);
        project.Pending?.Cancel();
        var cancel = project.Pending = new CancellationTokenSource();
        var open = Snapshot();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(300, cancel.Token);
                var errors = project.Language.Analyze(open);
                lock (project.Reported)
                {
                    if (cancel.IsCancellationRequested) return;
                    var byFile = errors.GroupBy(e => e.File, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
                    foreach (var f in project.Reported.Except(byFile.Keys, StringComparer.OrdinalIgnoreCase).ToList()) Publish(f, [], open);
                    foreach (var (f, list) in byFile) Publish(f, list, open);
                    project.Reported.Clear();
                    project.Reported.UnionWith(byFile.Keys);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Console.Error.WriteLine(e); }
        });
    }

    void Publish(string file, List<Diagnostic> errors, Dictionary<string, string> open)
    {
        var lines = (open.TryGetValue(file, out var t) ? t : File.Exists(file) ? File.ReadAllText(file) : "").Split('\n');
        Send(new()
        {
            ["method"] = "textDocument/publishDiagnostics",
            ["params"] = new JsonObject
            {
                ["uri"] = UriOf(file),
                ["diagnostics"] = new JsonArray(errors.Select(e =>
                {
                    int line = Math.Clamp(e.Line - 1, 0, lines.Length - 1);
                    var s = lines[line].TrimEnd();
                    // Senza colonna si segna tutta la riga, altrimenti la parola indicata.
                    int from = e.Col > 0 ? Math.Min(e.Col - 1, s.Length) : s.Length - s.TrimStart().Length, to = s.Length;
                    if (e.Col > 0) for (to = from; to < s.Length && (char.IsLetterOrDigit(s[to]) || s[to] == '_'); to++) { }
                    if (to == from) to++;
                    return (JsonNode)new JsonObject { ["range"] = Range(line, from, to), ["severity"] = 1, ["code"] = e.Code, ["source"] = "Macro#", ["message"] = e.Message };
                }).ToArray())
            }
        });
    }

    Dictionary<string, string> Snapshot() => new(_open);

    /// <summary>Il progetto è la cartella più vicina, salendo, che contiene un .csproj.</summary>
    Project ProjectOf(string file)
    {
        var own = Path.GetDirectoryName(file)!;
        var dir = own;
        for (var d = new DirectoryInfo(own); d != null; d = d.Parent)
            if (d.Exists && d.EnumerateFiles("*.csproj").Any()) { dir = d.FullName; break; }
        if (!_projects.TryGetValue(dir, out var p)) _projects[dir] = p = new(dir, sdkDir);
        return p;
    }

    /// <summary>Percorso del documento con le maiuscole usate sul disco: LanguageService confronta i nomi alla lettera.</summary>
    string FileOf(JsonNode p)
    {
        var local = new System.Uri((string)p["textDocument"]!["uri"]!).LocalPath;
        // Con i due punti codificati ('file:///C%3A/...') .NET restituisce '/C:/...'.
        if (local.Length > 2 && local[0] is '/' or '\\' && local[2] == ':') local = local[1..];
        var path = Path.GetFullPath(local);
        if (_open.Keys.FirstOrDefault(k => k.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } known) return known;
        var project = ProjectOf(path);
        return Directory.Exists(project.Dir)
            ? Directory.EnumerateFiles(project.Dir, Path.GetFileName(path), SearchOption.AllDirectories).FirstOrDefault(f => f.Equals(path, StringComparison.OrdinalIgnoreCase)) ?? path
            : path;
    }

    (string File, string Text, int Offset) Position(JsonNode p)
    {
        var file = FileOf(p);
        if (!_open.TryGetValue(file, out var text)) _open[file] = text = File.ReadAllText(file);
        int line = (int)p["position"]!["line"]!, offset = 0;
        for (; line > 0 && text.IndexOf('\n', offset) is >= 0 and var n; line--) offset = n + 1;
        return (file, text, Math.Min(offset + (int)p["position"]!["character"]!, text.Length));
    }

    static string UriOf(string file) => new System.Uri(file).AbsoluteUri;

    static JsonObject Range(int line, int from, int to) => new()
    {
        ["start"] = new JsonObject { ["line"] = line, ["character"] = from },
        ["end"] = new JsonObject { ["line"] = line, ["character"] = to }
    };

    void Fail(JsonNode id, int code, string message) =>
        Send(new() { ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } });

    void Send(JsonObject msg)
    {
        msg["jsonrpc"] = "2.0";
        var body = JsonSerializer.SerializeToUtf8Bytes(msg);
        lock (_write)
        {
            output.Write(Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n"));
            output.Write(body);
            output.Flush();
        }
    }

    JsonNode? Read()
    {
        int length = -1;
        while (true)
        {
            var line = new StringBuilder();
            for (int b; (b = input.ReadByte()) != '\n';)
            {
                if (b < 0) return null;
                if (b != '\r') line.Append((char)b);
            }
            if (line.Length == 0) break;
            var header = line.ToString();
            if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(header[15..]);
        }
        if (length < 0) return null;
        var body = new byte[length];
        input.ReadExactly(body);
        return JsonNode.Parse(body);
    }
}
