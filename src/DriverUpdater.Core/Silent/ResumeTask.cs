using System.Diagnostics;
using System.Text;
using System.Xml.Linq;

namespace DriverUpdater.Core.Silent;

/// <summary>
/// Tarefa agendada que continua o modo silencioso quando o Windows liga. Roda como SYSTEM, então não depende
/// de login automático nem de aprovação do UAC.
/// </summary>
public sealed class ResumeTask(string name = "DriverUpdater - continuar")
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    /// <summary>Em XML porque o schtasks limita o comando a 261 caracteres e não roda na bateria por padrão.</summary>
    internal static string BuildXml(string exePath, string arguments) =>
        new XElement(Ns + "Task", new XAttribute("version", "1.2"),
            new XElement(Ns + "Triggers",
                new XElement(Ns + "BootTrigger", new XElement(Ns + "Delay", "PT30S"))),
            new XElement(Ns + "Principals",
                new XElement(Ns + "Principal", new XAttribute("id", "Author"),
                    new XElement(Ns + "UserId", "S-1-5-18"),
                    new XElement(Ns + "RunLevel", "HighestAvailable"))),
            new XElement(Ns + "Settings",
                new XElement(Ns + "DisallowStartIfOnBatteries", false),
                new XElement(Ns + "StopIfGoingOnBatteries", false),
                new XElement(Ns + "ExecutionTimeLimit", "PT4H")),
            new XElement(Ns + "Actions", new XAttribute("Context", "Author"),
                new XElement(Ns + "Exec",
                    new XElement(Ns + "Command", exePath),
                    new XElement(Ns + "Arguments", arguments)))).ToString();

    public async Task CreateAsync(string exePath, string arguments)
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, BuildXml(exePath, arguments), Encoding.Unicode);
            var (code, output) = await RunAsync("schtasks.exe", "/create", "/tn", name, "/xml", file, "/f");
            if (code != 0) throw new InvalidOperationException($"schtasks falhou ({code}): {output.Trim()}");
        }
        finally { File.Delete(file); }
    }

    public async Task<bool> ExistsAsync() => (await RunAsync("schtasks.exe", "/query", "/tn", name)).Code == 0;

    public async Task DeleteAsync()
    {
        if (!await ExistsAsync()) return;
        var (code, output) = await RunAsync("schtasks.exe", "/delete", "/tn", name, "/f");
        if (code != 0) throw new InvalidOperationException($"schtasks falhou ({code}): {output.Trim()}");
    }

    internal static async Task<(int Code, string Output)> RunAsync(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Não foi possível iniciar {exe}.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdout + await stderr);
    }
}
