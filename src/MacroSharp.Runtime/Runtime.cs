using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace MacroSharp.Runtime;

/// <summary>Errore sollevato da 'err' o da un controllo sui dati.</summary>
public sealed class MsError(object? message, Exception? inner = null) : Exception(message?.ToString(), inner)
{
    public override string ToString() => Message;
}

/// <summary>Implementata dalle classi generate da 'tbl'.</summary>
public interface IMsRecord
{
    void MsIns();
    void MsUpd();
    void MsDel();
    void MsCheck();
}

/// <summary>Funzioni disponibili ovunque nel linguaggio.</summary>
public static class MsFunzioni
{
    public static string inp(string prompt = "") { Console.Write(prompt); return Console.ReadLine() ?? ""; }

    /// <summary>Converte un testo in numero, secondo le impostazioni locali.</summary>
    public static decimal num(string s) =>
        decimal.TryParse(s, NumberStyles.Number, CultureInfo.CurrentCulture, out var v) ? v : throw new MsError($"'{s}' non è un numero");
}

/// <summary>Operazioni richiamate dal codice generato.</summary>
public static class Ms
{
    static MsDb? _db;

    public static MsDb Db => _db ?? throw new InvalidOperationException("Il progetto non contiene tabelle");

    public static int Run(Func<string, MsDb>? create, Action main)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            if (create != null)
            {
                _db = create(Environment.GetEnvironmentVariable("MACROSHARP_DB") ?? Path.Combine(AppContext.BaseDirectory, "dati.db"));
                _db.SyncSchema();
            }
            main();
            _db?.CheckDirty();
            return 0;
        }
        catch (MsError e) { Console.Error.WriteLine("Errore: " + e.Message); return 1; }
        catch (Exception e) { Console.Error.WriteLine("Errore imprevisto: " + e); return 2; }
        finally { _db?.Dispose(); _db = null; }
    }

    public static void Out(params object?[]? values) => Console.WriteLine(values == null ? "" : string.Join(" ", values));

    public static T Ins<T>(T row) where T : class { Db.Add(row); Db.Flush(); return row; }

    public static void Save<T>(T row) where T : class { Db.Enroll(row); Db.Flush(); }

    public static void DelOne<T>(T row) where T : class { Db.Flush(() => Db.Remove(row)); }

    public static void Del<T>(IQueryable<T> rows) where T : class { var list = rows.ToList(); Db.Flush(() => Db.RemoveRange(list)); }

    public static IEnumerable<T> Read<T>(IQueryable<T> rows) where T : class
    {
        foreach (var r in rows.ToList()) yield return r;
        Db.CheckDirty();
    }

    public static List<T> Upd<T>(IQueryable<T> rows) where T : class
    {
        var list = rows.ToList();
        foreach (var r in list) Db.Enroll(r);
        return list;
    }

    public static MsScope Scope() => new(Db);
}

/// <summary>Transazione annidabile: conferma davvero solo la più esterna.</summary>
public sealed class MsScope : IDisposable
{
    readonly MsDb _db;
    bool _done;

    internal MsScope(MsDb db) { _db = db; db.Begin(); }
    public void Commit() { _db.Commit(); _done = true; }
    public void Dispose() { if (!_done) _db.Rollback(); }
}
