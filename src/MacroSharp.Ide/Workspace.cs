using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MacroSharp.Language;

namespace MacroSharp.Ide;

public sealed class Project(string path)
{
    public string Path { get; } = path;
    public string Dir { get; } = System.IO.Path.GetDirectoryName(path)!;
    public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(path);
    public LanguageService Language { get; } = new(System.IO.Path.GetDirectoryName(path)!, Sdk.Dir);

    public bool Contains(string file) => file.StartsWith(Dir + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}

public static class Sdk
{
    /// <summary>L'SDK accanto all'IDE; durante lo sviluppo quello in dist del repository.</summary>
    public static readonly string Dir = Find();

    static string Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            foreach (var c in new[] { Path.Combine(d.FullName, "sdk"), Path.Combine(d.FullName, "dist", "sdk") })
                if (File.Exists(Path.Combine(c, "msc", "msc.dll"))) return c + Path.DirectorySeparatorChar;
        return Path.Combine(AppContext.BaseDirectory, "sdk") + Path.DirectorySeparatorChar;
    }
}

public sealed class Solution
{
    public required string Path { get; init; }
    public List<Project> Projects { get; } = [];
    public Project? Startup { get; set; }
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public static Solution Load(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        var s = new Solution { Path = path };
        var dir = System.IO.Path.GetDirectoryName(path)!;
        IEnumerable<string> files = System.IO.Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".slnx" => XDocument.Load(path).Descendants("Project").Select(p => (string)p.Attribute("Path")!),
            ".sln" => Regex.Matches(File.ReadAllText(path), "^Project\\(.*?\\) = \".*?\", \"(.*?\\.csproj)\"", RegexOptions.Multiline).Select(m => m.Groups[1].Value),
            _ => [path]
        };
        foreach (var f in files.Select(f => System.IO.Path.GetFullPath(System.IO.Path.Combine(dir, f))).Where(File.Exists)) s.Projects.Add(new(f));
        s.Startup = s.Projects.FirstOrDefault();
        return s;
    }
}

public static class Templates
{
    public static readonly string[] Names = ["Applicazione console", "Gestionale con database"];

    /// <summary>Crea la cartella del progetto e ne restituisce il file.</summary>
    public static string Create(string parent, string name, int template)
    {
        var dir = Path.Combine(parent, name);
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(f => Path.GetExtension(f) is not (".sln" or ".slnx")))
            throw new IOException($"La cartella '{dir}' esiste già e non è vuota");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, name + ".csproj");
        File.WriteAllText(file, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <MacroSharpHome Condition="'$(MacroSharpHome)' == ''">{System.Security.SecurityElement.Escape(Sdk.Dir)}</MacroSharpHome>
              </PropertyGroup>
              <Import Project="$(MacroSharpHome)MacroSharp.targets" />
            </Project>
            """);
        if (template == 0) File.WriteAllText(Path.Combine(dir, "Main.mcs"), "proc Main()\r\n{\r\n    var nome = inp(\"Come ti chiami? \");\r\n    out \"Ciao {nome}!\";\r\n}\r\n");
        else
        {
            File.WriteAllText(Path.Combine(dir, "Tabelle.mcs"), "tbl Cliente\r\n{\r\n    Nome: text[100] req;\r\n    Fido: dec = 1000;\r\n}\r\n\r\ntbl Ordine\r\n{\r\n    Cliente: Cliente req;\r\n    Data: date = date.FromDateTime(dt.Today);\r\n    Importo: dec;\r\n}\r\n");
            File.WriteAllText(Path.Combine(dir, "Main.mcs"), "proc Main()\r\n{\r\n    if !Cliente.All.Any()\r\n    {\r\n        var c = ins Cliente { Nome = \"Rossi\", Fido = 2000 };\r\n        ins Ordine { Cliente = c, Importo = 150 };\r\n    }\r\n\r\n    each o in Ordine by o.Data desc\r\n    {\r\n        out o.Data, o.Cliente.Nome, \"{o.Importo:0.00}\";\r\n    }\r\n}\r\n");
        }
        return file;
    }
}

public static class Dotnet
{
    static ProcessStartInfo Info(string dir, IEnumerable<string> args)
    {
        var i = new ProcessStartInfo("dotnet", args)
        {
            WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        i.Environment["DOTNET_CLI_FORCE_UTF8_ENCODING"] = "1";
        i.Environment["MSBUILDTERMINALLOGGER"] = "off";
        return i;
    }

    public static async Task<int> Run(string dir, Action<string> line, params string[] args)
    {
        using var p = new Process { StartInfo = Info(dir, args) };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) line(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) line(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        await p.WaitForExitAsync();
        return p.ExitCode;
    }

    public static async Task RunOrThrow(string dir, params string[] args)
    {
        var log = new StringBuilder();
        if (await Run(dir, l => { lock (log) log.AppendLine(l); }, args) != 0) throw new InvalidOperationException(log.ToString());
    }
}
