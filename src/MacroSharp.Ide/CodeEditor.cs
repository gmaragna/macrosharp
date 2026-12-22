using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Indentation.CSharp;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Search;
using MacroSharp.Compiler;
using MacroSharp.Language;

namespace MacroSharp.Ide;

public static class Highlighting
{
    /// <summary>Colori dell'editor, costruiti dalle stesse parole chiave del compilatore.</summary>
    public static readonly IHighlightingDefinition Macro = Build();

    static IHighlightingDefinition Build()
    {
        static string Words(IEnumerable<string> w) => string.Concat(w.Select(x => $"<Word>{x}</Word>"));
        var csharp = "class static public private return foreach break continue using namespace string decimal double void async await this is as".Split(' ').Except(Kw.All);
        var xml = $"""
            <SyntaxDefinition name="Macro#" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
              <Color name="K" foreground="#0000FF"/><Color name="M" foreground="#8F08C4"/><Color name="T" foreground="#2B91AF"/>
              <Color name="S" foreground="#A31515"/><Color name="C" foreground="#008000"/><Color name="N" foreground="#098658"/>
              <RuleSet>
                <Span color="C" begin="//"/>
                <Span color="C" multiline="true" begin="/\*" end="\*/"/>
                <Span color="S"><Begin>"</Begin><End>"</End><RuleSet><Span begin="\\" end="."/></RuleSet></Span>
                <Rule color="M">\$[A-Za-z_]\w*</Rule>
                <Keywords color="M">{Words([Kw.Macro, Kw.Use, Kw.CSharp])}</Keywords>
                <Keywords color="K">{Words(Kw.All.Except([Kw.Macro, Kw.Use, Kw.CSharp]).Concat(csharp))}</Keywords>
                <Keywords color="T">{Words(Kw.Types.Keys)}</Keywords>
                <Rule color="N">\b\d[\d_]*(\.\d+)?[A-Za-z]?\b</Rule>
              </RuleSet>
            </SyntaxDefinition>
            """;
        using var r = XmlReader.Create(new StringReader(xml));
        return HighlightingLoader.Load(r, HighlightingManager.Instance);
    }

    public static IHighlightingDefinition? For(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".mcs" => Macro,
        ".cs" => HighlightingManager.Instance.GetDefinition("C#"),
        ".csproj" or ".xml" or ".targets" => HighlightingManager.Instance.GetDefinition("XML"),
        _ => null
    };
}

/// <summary>Editor di un file con IntelliSense, descrizioni ed errori sottolineati.</summary>
public sealed class CodeEditor : TextEditor
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    readonly Squiggles _squiggles;
    readonly FoldingManager? _folding;
    readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse, MaxWidth = 560 };
    CompletionWindow? _completion;
    int _request;

    public string FilePath { get; }
    public Project? Project { get; }
    public bool IsMacro { get; }

    /// <summary>Testi aperti nell'IDE, che prevalgono su quelli salvati.</summary>
    public required Func<Dictionary<string, string>> OpenTexts { get; init; }

    /// <summary>L'utente ha smesso di scrivere.</summary>
    public event Action? Edited;

    public CodeEditor(string file, Project? project)
    {
        (FilePath, Project) = (file, project);
        IsMacro = Path.GetExtension(file).Equals(".mcs", StringComparison.OrdinalIgnoreCase);
        FontFamily = new FontFamily("Cascadia Mono, Consolas");
        FontSize = 14;
        ShowLineNumbers = true;
        SyntaxHighlighting = Highlighting.For(file);
        Options.ConvertTabsToSpaces = true;
        Options.HighlightCurrentLine = true;
        Options.EnableHyperlinks = Options.EnableEmailHyperlinks = false;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Load(file);
        SearchPanel.Install(TextArea);
        _squiggles = new(this);
        TextArea.TextView.BackgroundRenderers.Add(_squiggles);
        if (IsMacro || file.EndsWith(".cs"))
        {
            TextArea.IndentationStrategy = new CSharpIndentationStrategy(Options);
            _folding = FoldingManager.Install(TextArea);
            UpdateFolding();
        }
        TextChanged += (_, _) => { _timer.Stop(); _timer.Start(); };
        _timer.Tick += (_, _) => { _timer.Stop(); UpdateFolding(); Edited?.Invoke(); };
        if (IsMacro)
        {
            TextArea.TextEntered += OnEntered;
            TextArea.TextEntering += OnEntering;
        }
        MouseHover += OnHover;
        MouseHoverStopped += (_, _) => _tip.IsOpen = false;
    }

    public string WordAtCaret() => WordAt(CaretOffset);

    string WordAt(int offset)
    {
        int s = offset, e = offset;
        while (s > 0 && IsWord(Document.GetCharAt(s - 1))) s--;
        while (e < Document.TextLength && IsWord(Document.GetCharAt(e))) e++;
        return Document.GetText(s, e - s);
    }

    static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    public void GoTo(int line, int col)
    {
        line = Math.Clamp(line, 1, Document.LineCount);
        var l = Document.GetLineByNumber(line);
        CaretOffset = l.Offset + (col > 0 ? Math.Min(col - 1, l.Length) : Document.GetText(l).TakeWhile(char.IsWhiteSpace).Count());
        ScrollToLine(line);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => TextArea.Focus());
    }

    public void SetErrors(IEnumerable<Diagnostic> errors) { _squiggles.Errors = errors.Where(d => d.File.Equals(FilePath, StringComparison.OrdinalIgnoreCase)).ToList(); TextArea.TextView.InvalidateLayer(KnownLayer.Selection); }

    void OnEntering(object sender, TextCompositionEventArgs e)
    {
        // Un simbolo conferma la proposta scelta con le frecce, come in Visual Studio.
        if (_completion != null && e.Text.Length > 0 && !IsWord(e.Text[0]))
        {
            if (e.Text[0] is '.' or '(' or ';' or ',' or ')') _completion.CompletionList.RequestInsertion(e); else _completion.Close();
        }
    }

    void OnEntered(object sender, TextCompositionEventArgs e)
    {
        if (_completion != null || e.Text.Length == 0) return;
        char c = e.Text[0];
        bool firstLetter = (char.IsLetter(c) || c == '_') && WordAt(CaretOffset).Length == 1;
        if (c == '.' || firstLetter) _ = Complete();
    }

    public async Task Complete()
    {
        if (!IsMacro || Project == null) return;
        int id = ++_request, offset = CaretOffset;
        var open = OpenTexts();
        var list = await Task.Run(() => Project.Language.Complete(open, FilePath, offset));
        // Nel frattempo l'utente può aver proseguito a scrivere la stessa parola, o essere andato altrove.
        int start = offset;
        while (start > 0 && start <= Document.TextLength && IsWord(Document.GetCharAt(start - 1))) start--;
        if (id != _request || _completion != null || list.Count == 0 || CaretOffset < start || CaretOffset > Document.TextLength) return;
        var typed = Document.GetText(start, CaretOffset - start);
        if (!typed.All(IsWord) || typed.Length > 0 && !list.Any(x => x.Text.Contains(typed, StringComparison.OrdinalIgnoreCase))) return;

        _completion = new CompletionWindow(TextArea) { StartOffset = start, EndOffset = CaretOffset, Width = 280, CloseWhenCaretAtBeginning = false };
        foreach (var x in list.OrderBy(x => x.Kind).ThenBy(x => x.Text, StringComparer.OrdinalIgnoreCase)) _completion.CompletionList.CompletionData.Add(new CompletionItem(x));
        _completion.Closed += (_, _) => _completion = null;
        _completion.Show();
        if (typed.Length > 0) _completion.CompletionList.SelectItem(typed);
    }

    async void OnHover(object sender, MouseEventArgs e)
    {
        if (GetPositionFromPoint(e.GetPosition(this)) is not { } pos) return;
        e.Handled = true;
        int offset = Document.GetOffset(pos.Location);
        var error = string.Join("\n", _squiggles.Errors.Where(d => d.Line == pos.Line).Select(d => $"{d.Code}: {d.Message}"));
        var info = await Definition(offset);
        var text = string.Join("\n\n", new[] { info?.Text, error }.Where(s => !string.IsNullOrEmpty(s)));
        if (text == "" || !IsMouseOver) return;
        _tip.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        _tip.IsOpen = true;
    }

    public async Task<HoverInfo?> Definition(int offset)
    {
        if (!IsMacro || Project == null) return null;
        var open = OpenTexts();
        return await Task.Run(() => Project.Language.Info(open, FilePath, offset));
    }

    void UpdateFolding()
    {
        if (_folding == null) return;
        var res = new List<NewFolding>();
        var stack = new Stack<int>();
        for (int i = 0; i < Document.TextLength; i++)
        {
            var c = Document.GetCharAt(i);
            if (c == '{') stack.Push(i);
            else if (c == '}' && stack.TryPop(out var s) && Document.GetLineByOffset(s) != Document.GetLineByOffset(i)) res.Add(new(s, i + 1));
        }
        _folding.UpdateFoldings(res.OrderBy(f => f.StartOffset), -1);
    }

    sealed class Squiggles(TextEditor editor) : IBackgroundRenderer
    {
        static readonly Pen Red = new(Brushes.Red, 1);
        public List<Diagnostic> Errors { get; set; } = [];
        public KnownLayer Layer => KnownLayer.Selection;

        public void Draw(TextView view, DrawingContext dc)
        {
            if (!view.VisualLinesValid) return;
            foreach (var line in Errors.Select(e => e.Line).Distinct())
            {
                if (line < 1 || line > editor.Document.LineCount) continue;
                var l = editor.Document.GetLineByNumber(line);
                int indent = editor.Document.GetText(l).TakeWhile(char.IsWhiteSpace).Count();
                var seg = new TextSegment { StartOffset = Math.Min(l.Offset + indent, l.EndOffset), EndOffset = l.EndOffset };
                foreach (var r in BackgroundGeometryBuilder.GetRectsForSegment(view, seg))
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(new(r.Left, r.Bottom), false, false);
                        int n = 1;
                        for (double x = r.Left + 3; x <= Math.Max(r.Right, r.Left + 12); x += 3, n++) c.LineTo(new(x, r.Bottom - (n % 2 == 0 ? 0 : 3)), true, false);
                    }
                    dc.DrawGeometry(null, Red, g);
                }
            }
        }
    }
}

public sealed class CompletionItem(CompletionEntry entry) : ICompletionData
{
    static readonly Dictionary<CompletionKind, (string Letter, Brush Color)> Icons = new()
    {
        [CompletionKind.Local] = ("v", Brushes.SteelBlue), [CompletionKind.Member] = ("m", Brushes.SlateGray), [CompletionKind.Routine] = ("p", Brushes.DarkOrchid),
        [CompletionKind.Table] = ("t", Brushes.DarkOrange), [CompletionKind.Macro] = ("M", Brushes.MediumVioletRed), [CompletionKind.Keyword] = ("k", Brushes.RoyalBlue), [CompletionKind.Type] = ("T", Brushes.Teal)
    };

    public ImageSource? Image => null;
    public string Text => entry.Text;
    public double Priority => entry.Kind switch { CompletionKind.Local => 3, CompletionKind.Routine or CompletionKind.Table or CompletionKind.Keyword => 2, CompletionKind.Member or CompletionKind.Macro => 1, _ => 0 };

    public object Content
    {
        get
        {
            var (letter, color) = Icons[entry.Kind];
            var t = new TextBlock();
            t.Inlines.Add(new System.Windows.Documents.Run(letter + "  ") { Foreground = color, FontWeight = FontWeights.Bold });
            t.Inlines.Add(entry.Text);
            return t;
        }
    }

    public object Description => new TextBlock { Text = entry.Description == "" ? entry.Text : entry.Description, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };

    public void Complete(TextArea area, ISegment segment, EventArgs e) => area.Document.Replace(segment, entry.Text);
}
