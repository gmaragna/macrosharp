using MacroSharp.Server;

// Uso: msls <cartella sdk>. Parla il Language Server Protocol su stdin e stdout.
if (args.Length != 1) { Console.Error.WriteLine("Uso: msls <cartella sdk>"); return 2; }
using var input = Console.OpenStandardInput();
using var output = Console.OpenStandardOutput();
Console.SetOut(Console.Error); // Su stdout passano solo i messaggi del protocollo.
new LspServer(input, output, args[0]).Run();
return 0;
