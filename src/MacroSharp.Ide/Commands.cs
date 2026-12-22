using System.Windows.Input;

namespace MacroSharp.Ide;

public static class Commands
{
    static RoutedUICommand Make(string text, Key key = Key.None, ModifierKeys mod = ModifierKeys.None, string label = "") =>
        new(text, text, typeof(Commands), key == Key.None ? [] : [new KeyGesture(key, mod, label)]);

    const ModifierKeys CtrlShift = ModifierKeys.Control | ModifierKeys.Shift;

    public static readonly RoutedUICommand
        NewProject = Make("Nuovo progetto", Key.N, CtrlShift, "Ctrl+Maiusc+N"),
        AddProject = Make("Aggiungi progetto"),
        OpenSolution = Make("Apri", Key.O, CtrlShift, "Ctrl+Maiusc+O"),
        NewFile = Make("Nuovo file", Key.A, CtrlShift, "Ctrl+Maiusc+A"),
        Rename = Make("Rinomina", Key.F2),
        DeleteItem = Make("Elimina"),
        SetStartup = Make("Progetto di avvio"),
        SaveAll = Make("Salva tutto", Key.S, CtrlShift, "Ctrl+Maiusc+S"),
        Build = Make("Compila", Key.B, CtrlShift, "Ctrl+Maiusc+B"),
        Run = Make("Avvia", Key.F5),
        Stop = Make("Arresta", Key.F5, ModifierKeys.Shift, "Maiusc+F5"),
        Complete = Make("Completa parola", Key.Space, ModifierKeys.Control, "Ctrl+Spazio"),
        GoToDefinition = Make("Vai alla definizione", Key.F12),
        ShowGenerated = Make("C# generato");
}
