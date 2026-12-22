using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace MacroSharp.Ide;

/// <summary>Finestra con campi e pulsanti OK/Annulla.</summary>
public class FormDialog : Window
{
    readonly StackPanel _panel = new() { Margin = new(16) };
    readonly TextBlock _error = new() { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) };
    protected Func<string?> Validate = () => null;

    protected FormDialog(Window owner, string title)
    {
        (Owner, Title, Width, SizeToContent) = (owner, title, 520, SizeToContent.Height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Content = _panel;
    }

    protected T Add<T>(string label, T control) where T : Control
    {
        _panel.Children.Add(new TextBlock { Text = label, Margin = new(0, 8, 0, 3) });
        AutomationProperties.SetName(control, label);
        control.Padding = new(4);
        _panel.Children.Add(control);
        return control;
    }

    protected void Raw(UIElement e) => _panel.Children.Add(e);

    protected void Buttons(string ok)
    {
        _panel.Children.Add(_error);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 14, 0, 0) };
        var yes = new Button { Content = ok, IsDefault = true, MinWidth = 90, Padding = new(10, 5, 10, 5) };
        yes.Click += (_, _) => { if (Validate() is { } m) _error.Text = m; else DialogResult = true; };
        row.Children.Add(yes);
        row.Children.Add(new Button { Content = "Annulla", IsCancel = true, MinWidth = 90, Padding = new(10, 5, 10, 5), Margin = new(8, 0, 0, 0) });
        _panel.Children.Add(row);
    }

    public static string? CheckName(string n) =>
        n.Trim() == "" ? "Scrivi un nome" : n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "Il nome contiene caratteri non ammessi" : null;
}

public sealed class NameDialog : FormDialog
{
    readonly TextBox _name;
    public string Value => _name.Text.Trim();

    public NameDialog(Window owner, string title, string label, string initial, Func<string, string?> check) : base(owner, title)
    {
        _name = Add(label, new TextBox { Text = initial });
        Validate = () => CheckName(Value) ?? check(Value);
        Buttons("OK");
        Loaded += (_, _) => { _name.Focus(); _name.Select(0, Path.GetFileNameWithoutExtension(initial).Length); };
    }
}

public sealed class NewProjectDialog : FormDialog
{
    readonly ListBox _template;
    readonly TextBox _name, _dir;
    public int TemplateIndex => _template.SelectedIndex;
    public string ProjectName => _name.Text.Trim();
    public string Location => _dir.Text.Trim();

    public NewProjectDialog(Window owner, string location, bool fixedLocation) : base(owner, fixedLocation ? "Aggiungi nuovo progetto" : "Nuovo progetto Macro#")
    {
        _template = Add("Modello", new ListBox { ItemsSource = Templates.Names, SelectedIndex = 0, Height = 64 });
        _name = Add("Nome del progetto", new TextBox { Text = "NuovoProgetto" });
        _dir = Add("Percorso", new TextBox { Text = location });
        var browse = new Button { Content = "Sfoglia...", HorizontalAlignment = HorizontalAlignment.Right, Padding = new(10, 3, 10, 3), Margin = new(0, 6, 0, 0) };
        browse.Click += (_, _) => { var d = new OpenFolderDialog { InitialDirectory = _dir.Text }; if (d.ShowDialog(this) == true) _dir.Text = d.FolderName; };
        Raw(browse);
        Validate = () => CheckName(ProjectName) ?? (!Path.IsPathFullyQualified(Location) ? "Indica un percorso completo" : Directory.Exists(Path.Combine(Location, ProjectName)) ? "Esiste già una cartella con questo nome" : null);
        Buttons("Crea");
        Loaded += (_, _) => { _name.Focus(); _name.SelectAll(); };
    }
}
