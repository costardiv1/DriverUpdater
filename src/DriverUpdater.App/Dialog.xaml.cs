using System.Windows;

namespace DriverUpdater.App;

/// <summary>Caixa de mensagem no visual do programa.</summary>
public partial class Dialog : Window
{
    private Dialog(string heading, string body, string okText, bool canCancel)
    {
        InitializeComponent();
        Heading.Text = heading;
        Body.Text = body;
        OkButton.Content = okText;
        CancelButton.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
        // Sem botão Cancelar, o Esc fecha pelo próprio OK.
        OkButton.IsCancel = !canCancel;
        if (Application.Current.MainWindow is { IsLoaded: true } owner) Owner = owner;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    public static bool Confirm(string heading, string body, string okText) =>
        new Dialog(heading, body, okText, canCancel: true).ShowDialog() == true;

    public static void Info(string heading, string body) =>
        new Dialog(heading, body, "OK", canCancel: false).ShowDialog();

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
