using System.Text;
using MacroSharp.Compiler;

Console.OutputEncoding = new UTF8Encoding(false);
if (args is ["--guida", var guide]) { File.WriteAllText(guide, Path.GetExtension(guide) == ".html" ? Help.Html() : Help.Markdown(), new UTF8Encoding(false)); return 0; }
string? output = null;
var files = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--out" && i + 1 < args.Length) output = args[++i];
    else if (args[i].StartsWith('@')) files.AddRange(File.ReadAllLines(args[i][1..]).Where(l => l.Trim() != ""));
    else files.Add(args[i]);
}
if (output == null)
{
    Console.Error.WriteLine("Uso: msc --out generato.g.cs file.mcs [altri.mcs | @elenco.rsp]");
    return 2;
}

var result = Compilation.Compile(files.Select(f => (Path.GetFullPath(f), File.ReadAllText(f))));
foreach (var d in result.Diagnostics) Console.WriteLine(d);
if (result.Diagnostics.Count > 0) return 1;
// Se il risultato non cambia il file resta intatto, così MSBuild non ricompila per niente.
if (!File.Exists(output) || File.ReadAllText(output) != result.Code) File.WriteAllText(output, result.Code, new UTF8Encoding(true));
return 0;
