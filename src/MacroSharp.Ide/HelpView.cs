using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using MacroSharp.Compiler;

namespace MacroSharp.Ide;

/// <summary>Pagina F1: elenco delle voci a sinistra, spiegazione ed esempio a destra.</summary>
public sealed class HelpView : DockPanel
{
    readonly ListBox _list = new() { BorderThickness = new(0), FontSize = 13 };
    readonly TextBox _search = new() { Margin = new(8), Padding = new(4) };
    readonly StackPanel _page = new() { Margin = new(24, 16, 24, 24), MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ListCollectionView _view = new(Help.Topics.ToList());

    public HelpView()
    {
        Background = Brushes.White;
        System.Windows.Automation.AutomationProperties.SetName(_search, "Cerca nella guida");
        System.Windows.Automation.AutomationProperties.SetName(_list, "Voci della guida");
        _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(HelpTopic.Group)));
        _view.Filter = o => o is HelpTopic t && (t.Word + " " + t.Title + " " + t.Text).Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase);
        _search.TextChanged += (_, _) => _view.Refresh();
        _list.ItemsSource = _view;
        _list.SelectionChanged += (_, _) => { if (_list.SelectedItem is HelpTopic t) Render(t); };

        var item = new FrameworkElementFactory(typeof(TextBlock));
        item.SetBinding(TextBlock.TextProperty, new MultiBinding { StringFormat = "{0}  –  {1}", Bindings = { new Binding(nameof(HelpTopic.Word)), new Binding(nameof(HelpTopic.Title)) } });
        item.SetValue(MarginProperty, new Thickness(8, 2, 4, 2));
        _list.ItemTemplate = new DataTemplate { VisualTree = item };
        var head = new FrameworkElementFactory(typeof(TextBlock));
        head.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        head.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        head.SetValue(MarginProperty, new Thickness(6, 10, 0, 4));
        _list.GroupStyle.Add(new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = head } });

        var left = new DockPanel { Width = 290, Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF7)) };
        SetDock(_search, Dock.Top);
        left.Children.Add(_search);
        left.Children.Add(_list);
        SetDock(left, Dock.Left);
        Children.Add(left);
        Children.Add(new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Show("");
    }

    public void Show(string word)
    {
        _search.Text = "";
        _list.SelectedItem = Help.Find(word) ?? Help.Topics[0];
        _list.ScrollIntoView(_list.SelectedItem);
    }

    void Render(HelpTopic t)
    {
        _page.Children.Clear();
        _page.Children.Add(new TextBlock { Text = t.Word, FontSize = 28, FontFamily = new("Cascadia Mono, Consolas"), Foreground = Brushes.RoyalBlue });
        _page.Children.Add(new TextBlock { Text = t.Title, FontSize = 18, Margin = new(0, 0, 0, 12) });
        _page.Children.Add(new TextBlock { Text = t.Text, FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 21 });
        Heading("Sintassi");
        _page.Children.Add(Code(t.Syntax));
        Heading("Esempio");
        _page.Children.Add(Code(t.Example));
        var copy = new Button { Content = "Copia esempio", Padding = new(12, 5, 12, 5), Margin = new(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        copy.Click += (_, _) => { Clipboard.SetDataObject(t.Example.Replace("\n", "\r\n")); copy.Content = "Copiato"; };
        _page.Children.Add(copy);
    }

    void Heading(string s) => _page.Children.Add(new TextBlock { Text = s, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new(0, 18, 0, 6) });

    static Border Code(string s) => new()
    {
        BorderBrush = Brushes.Gainsboro, BorderThickness = new(1), Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFA)), Padding = new(10),
        Child = new TextEditor { Text = s, IsReadOnly = true, SyntaxHighlighting = Highlighting.Macro, FontFamily = new("Cascadia Mono, Consolas"), FontSize = 14, Background = Brushes.Transparent, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled }
    };
}
