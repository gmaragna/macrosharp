using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace MacroSharp.Runtime;

public abstract class MsDb(string file) : DbContext
{
    /// <summary>Righe che si possono modificare: quelle di 'upd' e 'save'.</summary>
    readonly HashSet<object> _enrolled = new(ReferenceEqualityComparer.Instance);
    int _depth;
    bool _doomed, _inHook;
    IDbContextTransaction? _tx;

    protected override void OnConfiguring(DbContextOptionsBuilder o) => o.UseSqlite($"Data Source={file}");

    internal void Enroll(object row) => _enrolled.Add(row);

    internal void Begin()
    {
        if (_depth == 0 && Database.CurrentTransaction == null) _tx = Database.BeginTransaction();
        _depth++;
    }

    internal void Commit()
    {
        Flush();
        if (_depth == 1) { _tx?.Commit(); _tx?.Dispose(); _tx = null; if (!_inHook) _enrolled.Clear(); }
        _depth--;
    }

    internal void Rollback()
    {
        if (--_depth > 0) { _doomed = true; return; }
        _tx?.Rollback(); _tx?.Dispose(); _tx = null;
        Reset();
    }

    void Reset() { _doomed = false; _enrolled.Clear(); ChangeTracker.Clear(); }

    void Failed() { if (_depth > 0) _doomed = true; else Reset(); }

    /// <summary>Una riga modificata senza 'upd' o 'save' verrebbe persa o salvata per caso: meglio fermarsi.</summary>
    internal void CheckDirty()
    {
        foreach (var e in ChangeTracker.Entries())
            if (e.State == EntityState.Modified && !_enrolled.Contains(e.Entity))
            {
                Failed();
                throw new MsError($"{e.Metadata.ClrType.Name}: riga modificata ma non salvata. Usa 'upd' al posto di 'each', oppure 'save'");
            }
    }

    /// <param name="change">Modifica da eseguire prima: EF può rifiutarla subito, e l'errore va trattato come quelli di salvataggio.</param>
    internal void Flush(Action? change = null)
    {
        // Le modifiche fatte da un evento vengono raccolte dal salvataggio che lo ha avviato.
        if (_inHook) { change?.Invoke(); return; }
        if (_doomed) throw new MsError("Transazione annullata da un errore precedente");
        try
        {
            change?.Invoke();
            RunHooks();
            SaveChanges();
        }
        catch (Exception e)
        {
            Failed();
            if (e is DbUpdateException or InvalidOperationException) throw new MsError("Salvataggio non riuscito: " + Explain(e), e);
            throw;
        }
        if (_depth == 0) _enrolled.Clear();
    }

    void RunHooks()
    {
        var done = new HashSet<object>(ReferenceEqualityComparer.Instance);
        while (true)
        {
            CheckDirty();
            var pending = ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && !done.Contains(e.Entity)).ToList();
            if (pending.Count == 0) break;
            foreach (var e in pending)
            {
                done.Add(e.Entity);
                if (e.Entity is not IMsRecord r) continue;
                _inHook = true;
                try
                {
                    if (e.State == EntityState.Added) r.MsIns();
                    else if (e.State == EntityState.Modified) r.MsUpd();
                    else if (e.State == EntityState.Deleted) r.MsDel();
                }
                finally { _inHook = false; }
            }
        }
        foreach (var e in ChangeTracker.Entries())
            if (e.State is EntityState.Added or EntityState.Modified) (e.Entity as IMsRecord)?.MsCheck();
    }

    static string Explain(Exception e)
    {
        var m = e.GetBaseException().Message;
        if (m.Contains("UNIQUE constraint failed: ")) return "valore già presente in " + m.Split("failed: ")[1].TrimEnd('\'', '.');
        if (m.Contains("FOREIGN KEY constraint failed") || m.Contains("has been severed")) return "la riga è collegata ad altre righe, oppure punta a una riga che non esiste";
        return m;
    }

    /// <summary>Crea tabelle, colonne e indici mancanti. Non elimina e non cambia mai ciò che esiste.</summary>
    internal void SyncSchema()
    {
        var model = this.GetService<IDesignTimeModel>().Model;
        var wanted = this.GetService<IMigrationsModelDiffer>().GetDifferences(null, model.GetRelationalModel());
        var tables = Names("SELECT name AS Value FROM sqlite_master WHERE type='table'");
        var indexes = Names("SELECT name AS Value FROM sqlite_master WHERE type='index'");
        var ops = new List<MigrationOperation>();
        foreach (var op in wanted)
        {
            if (op is CreateTableOperation t && tables.Contains(t.Name))
            {
                var cols = Names($"SELECT name AS Value FROM pragma_table_info('{t.Name}')");
                foreach (var c in t.Columns.Where(c => !cols.Contains(c.Name)))
                {
                    if (!c.IsNullable) c.DefaultValue ??= c.ClrType == typeof(string) ? "" : Activator.CreateInstance(c.ClrType);
                    ops.Add(c);
                }
            }
            else if (op is CreateTableOperation || op is CreateIndexOperation i && !indexes.Contains(i.Name)) ops.Add(op);
        }
        if (ops.Count == 0) return;
        try
        {
            using var tx = Database.BeginTransaction();
            foreach (var cmd in this.GetService<IMigrationsSqlGenerator>().Generate(ops, model)) Database.ExecuteSqlRaw(cmd.CommandText.Replace("{", "{{").Replace("}", "}}"));
            tx.Commit();
        }
        catch (Exception e) { throw new MsError($"Impossibile aggiornare la struttura di '{file}': {e.Message}", e); }
    }

    HashSet<string> Names(string sql) => Database.SqlQueryRaw<string>(sql).AsEnumerable().ToHashSet(StringComparer.OrdinalIgnoreCase);
}
