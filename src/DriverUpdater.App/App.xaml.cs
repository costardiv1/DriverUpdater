using System.Windows;
using System.Windows.Threading;

namespace DriverUpdater.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"Erro inesperado:\n\n{e.Exception.Message}", "Driver Updater",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
