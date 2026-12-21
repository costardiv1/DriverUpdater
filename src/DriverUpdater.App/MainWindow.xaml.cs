using System.Windows;
using DriverUpdater.App.ViewModels;

namespace DriverUpdater.App;

public partial class MainWindow : Window
{
    public MainWindow() : this(new MainViewModel())
    {
        Loaded += async (_, _) => await ((MainViewModel)DataContext).InitializeAsync();
    }

    /// <summary>Abre com dados prontos, sem ler o sistema (usado para gerar imagens da interface).</summary>
    public MainWindow(MainViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
