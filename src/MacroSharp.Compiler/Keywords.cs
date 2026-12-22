namespace MacroSharp.Compiler;

/// <summary>Unico punto in cui si decide come si scrivono le parole chiave.
/// Per cambiarne una basta modificare la stringa: parser ed editor la leggono da qui.</summary>
public static class Kw
{
    // Oggetti
    public static readonly string Table = "tbl", Extend = "ext", Proc = "proc", Func = "func";
    // Macro e C#
    public static readonly string Macro = "mac", Use = "use", CSharp = "cs", Using = "using";
    // Campi
    public static readonly string Key = "key", Auto = "auto", Required = "req", Unique = "uniq", On = "on";
    // Dati
    public static readonly string Insert = "ins", Update = "upd", Delete = "del", Save = "save", Each = "each",
        In = "in", Where = "where", By = "by", Desc = "desc", Tx = "tx";
    // Flusso
    public static readonly string Var = "var", If = "if", Else = "else", While = "while", For = "for", Return = "ret",
        Break = "brk", Next = "next", Try = "try", Catch = "catch", Out = "out", Error = "err";

    public static readonly string[] All =
    [
        Table, Extend, Proc, Func, Macro, Use, CSharp, Using, Key, Auto, Required, Unique, On, Insert, Update, Delete,
        Save, Each, In, Where, By, Desc, Tx, Var, If, Else, While, For, Return, Break, Next, Try, Catch, Out, Error,
        "true", "false", "null", "new"
    ];

    /// <summary>Tipi ammessi nei campi delle tabelle e tipo C# corrispondente.</summary>
    public static readonly Dictionary<string, string> Types = new()
    {
        ["int"] = "int", ["long"] = "long", ["dec"] = "decimal", ["dbl"] = "double", ["bool"] = "bool",
        ["text"] = "string", ["date"] = "global::System.DateOnly", ["dt"] = "global::System.DateTime"
    };
}
