using System.Windows;

namespace MacroSharp.Ide;

public partial class App : Application
{
    void OnStartup(object sender, StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, a) =>
        {
            MessageBox.Show(a.Exception.Message, "Macro#", MessageBoxButton.OK, MessageBoxImage.Error);
            a.Handled = true;
        };
        var w = new MainWindow();
        w.Show();
        if (e.Args.Length > 0) w.OpenSolution(e.Args[0]);
    }
}
