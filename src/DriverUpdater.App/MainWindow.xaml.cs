using System.Windows;
using DriverUpdater.App.ViewModels;

namespace DriverUpdater.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await ((MainViewModel)DataContext).InitializeAsync();
    }
}
