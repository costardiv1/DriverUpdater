using System.Diagnostics;

namespace DriverUpdater.Core.Services;

/// <summary>Backup e restauração de drivers de terceiros usando o pnputil (nativo do Windows).</summary>
public sealed class BackupService
{
    // As pastas de dados mantêm o nome antigo do programa, para backups e histórico já feitos continuarem aparecendo.
    public static string DefaultBackupRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DriverUpdater", "Backups");

    /// <summary>
    /// Exporta todos os drivers de terceiros para uma pasta nova com data e hora. Retorna a pasta.
    /// <paramref name="copied"/> recebe quantos já foram copiados (o pnputil cria uma subpasta para cada um).
    /// </summary>
    public async Task<string> ExportAllAsync(IProgress<int>? copied = null, CancellationToken ct = default)
    {
        var folder = Path.Combine(DefaultBackupRoot, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
        Directory.CreateDirectory(folder);

        var export = RunPnpUtilAsync($"/export-driver * \"{folder}\"", ct);
        while (await Task.WhenAny(export, Task.Delay(300, CancellationToken.None)) != export)
            copied?.Report(Directory.GetDirectories(folder).Length);
        var (exitCode, output) = await export;
        if (exitCode != 0)
            throw new InvalidOperationException($"pnputil falhou (código {exitCode}): {output.Trim()}");
        return folder;
    }

    /// <summary>Reinstala todos os drivers (.inf) de uma pasta de backup.</summary>
    public async Task<string> RestoreAsync(string backupFolder, CancellationToken ct = default)
    {
        if (!Directory.Exists(backupFolder))
            throw new DirectoryNotFoundException(backupFolder);

        var (exitCode, output) = await RunPnpUtilAsync(
            $"/add-driver \"{Path.Combine(backupFolder, "*.inf")}\" /subdirs /install", ct);

        // 3010 = sucesso, mas é preciso reiniciar.
        if (exitCode is not (0 or 3010))
            throw new InvalidOperationException($"pnputil falhou (código {exitCode}): {output.Trim()}");
        return output;
    }

    public static IReadOnlyList<string> ListBackups() =>
        Directory.Exists(DefaultBackupRoot)
            ? Directory.GetDirectories(DefaultBackupRoot).OrderDescending().ToList()
            : [];

    private static async Task<(int ExitCode, string Output)> RunPnpUtilAsync(string args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo("pnputil.exe", args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Não foi possível iniciar o pnputil.");
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        return (process.ExitCode, await stdout + await stderr);
    }
}
