using System.Windows;
using DriverUpdater.Core.Silent;

namespace DriverUpdater.App;

public static class Program
{
    /// <summary>Sem argumentos abre a janela; com argumentos roda em modo silencioso.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["/?" or "/help" or "-h" or "--help"])
        {
            MessageBox.Show(SilentOptions.Usage, "Driver Updater");
            return 0;
        }
        if (args.Length > 0) return SilentProgram.Run(args);

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
