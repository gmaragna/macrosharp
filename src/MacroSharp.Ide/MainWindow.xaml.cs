using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Xml.Linq;
using AvalonDock.Layout;
using AvalonDock.Themes;
using MacroSharp.Compiler;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace MacroSharp.Ide;

public sealed record ErrorRow(string Code, string Message, string File, int Line, int Col)
{
    public string FileName => Path.GetFileName(File);
}

public partial class MainWindow : Window
{
    /// <summary>Nodo dell'albero: un file, una cartella oppure un progetto.</summary>
    sealed record Node(string Path, Project? Project, bool IsFile);

    static readonly Regex BuildError = new(@"^\s*(.*?)\((\d+),(\d+)(?:,\d+,\d+)?\): error (\w+): (.*?)(?: \[[^\]]*\])?$");
    static readonly Regex ToolError = new(@"^\s*(.*?)\s*: error (\w+): (.*?)(?: \[[^\]]*\])?$");

    Solution? _solution;
    Process? _running;
    bool _building;
    int _analysis;
    CodeEditor? _lastEditor;

    public MainWindow()
    {
        InitializeComponent();
        Dock.Theme = new Vs2013LightTheme();
        ShowHelpPage("");
    }

    IEnumerable<LayoutDocument> Docs => Dock.Layout.Descendents().OfType<LayoutDocument>();
    IEnumerable<(LayoutDocument Doc, CodeEditor Editor)> Editors => Docs.Where(d => d.Content is CodeEditor).Select(d => (d, (CodeEditor)d.Content));
    CodeEditor? Current => _lastEditor != null && Editors.Any(e => e.Editor == _lastEditor) ? _lastEditor : null;

    // ---------- Soluzione ----------

    public void OpenSolution(string path)
    {
        if (!CloseAll()) return;
        _solution = Solution.Load(path);
        Title = $"{_solution.Name} - Macro#";
        RefreshTree();
        Errors.ItemsSource = null;
        Status.Text = _solution.Projects.Count == 0 ? "La soluzione non contiene progetti" : "Soluzione aperta";
        if (_solution.Startup is { } p && Path.Combine(p.Dir, "Main.mcs") is var main && File.Exists(main)) OpenFile(main);
    }

    void OpenSolutionDialog(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "Soluzioni e progetti|*.sln;*.slnx;*.csproj" };
        if (d.ShowDialog(this) == true) OpenSolution(d.FileName);
    }

    async void NewProject(object s, RoutedEventArgs e)
    {
        var d = new NewProjectDialog(this, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MacroSharp"), false);
        if (d.ShowDialog() != true) return;
        await Busy("Creazione del progetto...", async () =>
        {
            // Come Visual Studio: la soluzione in una cartella e il progetto in una sottocartella.
            var dir = Path.Combine(d.Location, d.ProjectName);
            Directory.CreateDirectory(dir);
            var proj = Templates.Create(dir, d.ProjectName, d.TemplateIndex);
            await Dotnet.RunOrThrow(dir, "new", "sln", "-n", d.ProjectName, "--format", "sln");
            var sln = Path.Combine(dir, d.ProjectName + ".sln");
            await Dotnet.RunOrThrow(dir, "sln", sln, "add", proj);
            OpenSolution(sln);
        });
    }

    async void AddProject(object s, RoutedEventArgs e)
    {
        if (Path.GetExtension(_solution!.Path) == ".csproj") { MessageBox.Show(this, "Hai aperto un progetto singolo: per aggiungerne altri apri o crea una soluzione.", "Macro#"); return; }
        var dir = Path.GetDirectoryName(_solution.Path)!;
        var d = new NewProjectDialog(this, dir, true);
        if (d.ShowDialog() != true) return;
        await Busy("Aggiunta del progetto...", async () =>
        {
            var proj = Templates.Create(d.Location, d.ProjectName, d.TemplateIndex);
            await Dotnet.RunOrThrow(dir, "sln", _solution.Path, "add", proj);
            var startup = _solution.Startup?.Path;
            _solution = Solution.Load(_solution.Path);
            _solution.Startup = _solution.Projects.FirstOrDefault(p => p.Path == startup) ?? _solution.Startup;
            RefreshTree();
        });
    }

    async Task Busy(string text, Func<Task> work)
    {
        Status.Text = text;
        Mouse.OverrideCursor = Cursors.Wait;
        try { await work(); Status.Text = "Pronto"; }
        catch (Exception ex) { Status.Text = "Operazione non riuscita"; Mouse.OverrideCursor = null; MessageBox.Show(this, ex.Message, "Macro#", MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { Mouse.OverrideCursor = null; }
    }

    void RefreshTree()
    {
        Tree.Items.Clear();
        if (_solution == null) return;
        var root = Item("🗂", $"Soluzione '{_solution.Name}' ({_solution.Projects.Count} progetti)", new(_solution.Path, null, false));
        foreach (var p in _solution.Projects)
        {
            var n = Item("📦", p.Name, new(p.Path, p, false), p == _solution.Startup);
            Fill(n, p.Dir, p);
            root.Items.Add(n);
        }
        Tree.Items.Add(root);
    }

    static TreeViewItem Item(string icon, string text, Node node, bool bold = false)
    {
        var i = new TreeViewItem { Header = $"{icon} {text}", Tag = node, IsExpanded = true, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal };
        System.Windows.Automation.AutomationProperties.SetName(i, text);
        // Il clic destro seleziona, altrimenti il menu agirebbe su un altro nodo.
        i.PreviewMouseRightButtonDown += (s, e) => { if (FindItem(e.OriginalSource as DependencyObject) == s) i.IsSelected = true; };
        return i;
    }

    static TreeViewItem? FindItem(DependencyObject? d)
    {
        while (d != null && d is not TreeViewItem) d = System.Windows.Media.VisualTreeHelper.GetParent(d);
        return d as TreeViewItem;
    }

    static void Fill(TreeViewItem parent, string dir, Project p)
    {
        foreach (var d in Directory.GetDirectories(dir).Order())
        {
            if (Path.GetFileName(d) is var n && (n is "bin" or "obj" || n.StartsWith('.'))) continue;
            var i = Item("📁", n, new(d, p, false));
            Fill(i, d, p);
            parent.Items.Add(i);
        }
        foreach (var f in Directory.GetFiles(dir).Order())
        {
            var i = Item(Path.GetExtension(f) switch { ".mcs" => "📜", ".csproj" => "⚙", _ => "📄" }, Path.GetFileName(f), new(f, p, true));
            i.FontWeight = FontWeights.Normal;
            parent.Items.Add(i);
        }
    }

    Node? Selected => (Tree.SelectedItem as TreeViewItem)?.Tag as Node;

    Project? ActiveProject => Selected?.Project ?? Current?.Project ?? _solution?.Startup;

    void OnNodeSelected(object s, RoutedPropertyChangedEventArgs<object> e)
    {
        var rows = new Dictionary<string, string>();
        if (Selected is { } n)
        {
            rows["Nome"] = Path.GetFileName(n.Path);
            rows["Percorso"] = n.Path;
            if (n.IsFile && File.Exists(n.Path))
            {
                rows["Dimensione"] = $"{new FileInfo(n.Path).Length:N0} byte";
                rows["Modificato"] = File.GetLastWriteTime(n.Path).ToString("g");
            }
            else if (n.Project != null && n.Path == n.Project.Path)
            {
                foreach (var x in XDocument.Load(n.Path).Descendants().Where(x => x.Name.LocalName is "OutputType" or "TargetFramework")) rows[x.Name.LocalName == "OutputType" ? "Tipo di output" : "Framework"] = x.Value;
                rows["Avvio"] = n.Project == _solution!.Startup ? "Sì" : "No";
            }
        }
        Properties.ItemsSource = rows.ToList();
    }

    void OpenNode(object s, MouseButtonEventArgs e) { if (FindItem(e.OriginalSource as DependencyObject) != null && Selected is { IsFile: true } n) { OpenFile(n.Path); e.Handled = true; } }

    void TreeKey(object s, KeyEventArgs e)
    {
        if (Selected is not { IsFile: true } n) return;
        if (e.Key == Key.Enter) { OpenFile(n.Path); e.Handled = true; }
        else if (e.Key == Key.Delete) { Commands.DeleteItem.Execute(null, this); e.Handled = true; }
    }

    void SetStartup(object s, RoutedEventArgs e) { if (ActiveProject is { } p) { _solution!.Startup = p; RefreshTree(); } }

    void NewFile(object s, RoutedEventArgs e)
    {
        if (ActiveProject is not { } p) return;
        var dir = Selected is { } n && n.Project == p && n.Path != p.Path ? n.IsFile ? Path.GetDirectoryName(n.Path)! : n.Path : p.Dir;
        string Full(string v) => Path.Combine(dir, Path.HasExtension(v) ? v : v + ".mcs");
        var d = new NameDialog(this, "Nuovo file", "Nome del file", "Nuovo.mcs", v => File.Exists(Full(v)) ? "Esiste già un file con questo nome" : null);
        if (d.ShowDialog() != true) return;
        File.WriteAllText(Full(d.Value), "");
        RefreshTree();
        OpenFile(Full(d.Value));
    }

    void RenameItem(object s, RoutedEventArgs e)
    {
        var old = Selected!.Path;
        string Full(string v) => Path.Combine(Path.GetDirectoryName(old)!, v);
        var d = new NameDialog(this, "Rinomina", "Nuovo nome", Path.GetFileName(old), v => File.Exists(Full(v)) ? "Esiste già un file con questo nome" : null);
        if (d.ShowDialog() != true) return;
        var open = Editors.FirstOrDefault(x => Same(x.Editor.FilePath, old));
        if (open.Editor != null && !ConfirmClose(open.Doc, open.Editor)) return;
        File.Move(old, Full(d.Value));
        if (open.Doc != null) { open.Doc.Close(); OpenFile(Full(d.Value)); }
        RefreshTree();
    }

    void DeleteItem(object s, RoutedEventArgs e)
    {
        var f = Selected!.Path;
        if (MessageBox.Show(this, $"Spostare '{Path.GetFileName(f)}' nel Cestino?", "Macro#", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        FileSystem.DeleteFile(f, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        var open = Editors.FirstOrDefault(x => Same(x.Editor.FilePath, f));
        if (open.Editor != null) { open.Editor.IsModified = false; open.Doc.Close(); }
        RefreshTree();
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // ---------- Documenti ----------

    LayoutDocumentPane DocumentPane => Dock.Layout.Descendents().OfType<LayoutDocumentPane>().First();

    CodeEditor? OpenFile(string path)
    {
        var found = Editors.FirstOrDefault(x => Same(x.Editor.FilePath, path));
        if (found.Doc != null) { found.Doc.IsActive = true; return found.Editor; }
        if (!File.Exists(path)) return null;
        var ed = new CodeEditor(path, _solution?.Projects.Where(p => p.Contains(path)).MaxBy(p => p.Dir.Length)) { OpenTexts = OpenTexts };
        var doc = new LayoutDocument { Title = Path.GetFileName(path), ToolTip = path, Content = ed };
        void Mark() => doc.Title = Path.GetFileName(path) + (ed.IsModified ? "*" : "");
        DependencyPropertyDescriptor.FromProperty(ICSharpCode.AvalonEdit.TextEditor.IsModifiedProperty, typeof(CodeEditor)).AddValueChanged(ed, (_, _) => Mark());
        ed.Edited += () => _ = AnalyzeCode(ed.Project);
        ed.TextArea.Caret.PositionChanged += (_, _) => CaretInfo.Text = $"Riga {ed.TextArea.Caret.Line}  Colonna {ed.TextArea.Caret.Column}";
        doc.Closing += (_, a) => a.Cancel = !ConfirmClose(doc, ed);
        DocumentPane.Children.Add(doc);
        doc.IsActive = true;
        _lastEditor = ed;
        _ = AnalyzeCode(ed.Project);
        return ed;
    }

    Dictionary<string, string> OpenTexts() => Editors.ToDictionary(e => e.Editor.FilePath, e => e.Editor.Text, StringComparer.OrdinalIgnoreCase);

    bool ConfirmClose(LayoutDocument doc, CodeEditor ed)
    {
        if (!ed.IsModified) return true;
        var r = MessageBox.Show(this, $"Salvare le modifiche a '{Path.GetFileName(ed.FilePath)}'?", "Macro#", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes) ed.Save(ed.FilePath);
        if (r == MessageBoxResult.No) ed.IsModified = false;
        return r != MessageBoxResult.Cancel;
    }

    bool CloseAll()
    {
        foreach (var (d, ed) in Editors.ToList()) if (!ConfirmClose(d, ed)) return false;
        foreach (var (d, _) in Editors.ToList()) d.Close();
        return true;
    }

    void OnClosing(object? s, CancelEventArgs e) => e.Cancel = !CloseAll();
    void Exit(object s, RoutedEventArgs e) => Close();
    void SaveCurrent(object s, RoutedEventArgs e) => Current!.Save(Current.FilePath);
    void SaveAllFiles(object s, RoutedEventArgs e) => SaveModified();
    void SaveModified() { foreach (var (_, ed) in Editors) if (ed.IsModified) ed.Save(ed.FilePath); }

    void OnActiveChanged(object? s, EventArgs e) { if (Dock.ActiveContent is CodeEditor ed) _lastEditor = ed; CommandManager.InvalidateRequerySuggested(); }

    void NeedsSolution(object s, CanExecuteRoutedEventArgs e) => e.CanExecute = _solution != null;
    void NeedsEditor(object s, CanExecuteRoutedEventArgs e) => e.CanExecute = Current != null;
    void NeedsFile(object s, CanExecuteRoutedEventArgs e) => e.CanExecute = Selected is { IsFile: true } n && !n.Path.EndsWith(".csproj");
    void CanBuild(object s, CanExecuteRoutedEventArgs e) => e.CanExecute = _solution != null && !_building && _running == null;
    void CanStop(object s, CanExecuteRoutedEventArgs e) => e.CanExecute = _running != null;

    void ShowSolution(object s, RoutedEventArgs e) => SolutionPane.Show();
    void ShowProperties(object s, RoutedEventArgs e) => PropertiesPane.Show();
    void ShowErrors(object s, RoutedEventArgs e) => ErrorsPane.Show();
    void ShowOutput(object s, RoutedEventArgs e) => OutputPane.Show();

    // ---------- Linguaggio ----------

    async Task AnalyzeCode(Project? p)
    {
        if (p == null || _building) return;
        int id = ++_analysis;
        var open = OpenTexts();
        try
        {
            var found = await Task.Run(() => p.Language.Analyze(open));
            if (id == _analysis && !_building) SetErrors(found.Select(d => new ErrorRow(d.Code, d.Message, d.File, d.Line, d.Col)).ToList());
        }
        catch (IOException) { /* Un file può essere in scrittura: la prossima analisi lo rilegge. */ }
    }

    void SetErrors(List<ErrorRow> rows)
    {
        Errors.ItemsSource = rows;
        ErrorsPane.Title = rows.Count == 0 ? "Elenco errori" : $"Elenco errori ({rows.Count})";
        var d = rows.Select(r => new Diagnostic(r.File, r.Line, r.Col, r.Code, r.Message)).ToList();
        foreach (var (_, ed) in Editors) ed.SetErrors(d);
    }

    void OpenError(object s, MouseButtonEventArgs e) { if (Errors.SelectedItem is ErrorRow r) OpenFile(r.File)?.GoTo(r.Line, r.Col); }

    void CompleteCode(object s, RoutedEventArgs e) => _ = Current!.Complete();

    async void GoToDefinition(object s, RoutedEventArgs e)
    {
        var h = await Current!.Definition(Current.CaretOffset);
        if (h?.File != null) OpenFile(h.File)?.GoTo(h.Line, h.Col);
        else Status.Text = "Definizione non trovata";
    }

    void ShowHelp(object s, RoutedEventArgs e) => ShowHelpPage(Dock.ActiveContent is CodeEditor ed ? ed.WordAtCaret() : "");

    void ShowHelpPage(string word)
    {
        var doc = Docs.FirstOrDefault(d => d.Content is HelpView);
        if (doc == null) DocumentPane.Children.Add(doc = new LayoutDocument { Title = "Guida di Macro#", Content = new HelpView() });
        ((HelpView)doc.Content).Show(word);
        doc.IsActive = true;
    }

    void ShowGenerated(object s, RoutedEventArgs e)
    {
        var p = ActiveProject!;
        var f = Directory.Exists(Path.Combine(p.Dir, "obj")) ? Directory.GetFiles(Path.Combine(p.Dir, "obj"), "MacroSharp.g.cs", System.IO.SearchOption.AllDirectories).MaxBy(File.GetLastWriteTime) : null;
        if (f == null) { MessageBox.Show(this, "Compila il progetto per vedere il C# generato.", "Macro#"); return; }
        if (OpenFile(f) is { } ed) { ed.IsReadOnly = true; if (!ed.IsModified) ed.Load(f); }
    }

    // ---------- Compilazione ----------

    void Log(string line) => Dispatcher.BeginInvoke(() => { Output.AppendText(line + "\r\n"); Output.ScrollToEnd(); });

    async void BuildSolution(object s, RoutedEventArgs e) => await Build(_solution!.Path);

    async Task<bool> Build(string target)
    {
        SaveModified();
        _building = true;
        Output.Clear();
        OutputPane.IsActive = true;
        Status.Text = "Compilazione in corso...";
        var rows = new List<ErrorRow>();
        int code = 1;
        try
        {
            code = await Dotnet.Run(Path.GetDirectoryName(target)!, l =>
            {
                Log(l);
                lock (rows)
                {
                    // MSB3073 ripete soltanto che msc ha trovato errori, già elencati.
                    if (BuildError.Match(l) is { Success: true } m) { if (m.Groups[4].Value != "MSB3073") rows.Add(new(m.Groups[4].Value, m.Groups[5].Value, m.Groups[1].Value, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value))); }
                    else if (ToolError.Match(l) is { Success: true } t) rows.Add(new(t.Groups[2].Value, t.Groups[3].Value, t.Groups[1].Value, 0, 0));
                }
            }, "build", target, "-nologo", "-v:m", "-p:MacroSharpHome=" + Sdk.Dir.Replace('\\', '/'));
        }
        catch (Win32Exception ex) { Log("Impossibile avviare 'dotnet': serve .NET SDK 10. " + ex.Message); }
        finally { _building = false; }
        SetErrors(rows.Distinct().ToList());
        Status.Text = code == 0 ? "Compilazione riuscita" : "Compilazione non riuscita";
        (code == 0 ? OutputPane : ErrorsPane).IsActive = true;
        Log(code == 0 ? "========== Compilazione riuscita ==========" : "========== Compilazione non riuscita ==========");
        CommandManager.InvalidateRequerySuggested();
        return code == 0;
    }

    async void RunProject(object s, RoutedEventArgs e)
    {
        if (_solution!.Startup is not { } p || !await Build(p.Path)) return;
        var exe = "";
        await Dotnet.Run(p.Dir, l => exe += l, "msbuild", p.Path, "-getProperty:RunCommand", "-nologo", "-p:MacroSharpHome=" + Sdk.Dir.Replace('\\', '/'));
        exe = exe.Trim();
        if (!File.Exists(exe)) { MessageBox.Show(this, "Programma da avviare non trovato: " + exe, "Macro#"); return; }
        // cmd tiene aperta la finestra alla fine, come fa Visual Studio.
        _running = Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"\"{exe}\" & echo. & pause\"") { WorkingDirectory = p.Dir, UseShellExecute = true });
        Status.Text = $"{p.Name} in esecuzione";
        CommandManager.InvalidateRequerySuggested();
        await _running!.WaitForExitAsync();
        _running.Dispose();
        _running = null;
        Status.Text = "Pronto";
        CommandManager.InvalidateRequerySuggested();
    }

    void StopProject(object s, RoutedEventArgs e) => _running?.Kill(true);
}
