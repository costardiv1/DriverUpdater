using DriverUpdater.Core.Models;
using DriverUpdater.Core.Services;

namespace DriverUpdater.Core.Silent;

public sealed class WindowsSilentSystem : ISilentSystem
{
    private readonly WindowsUpdateService _windowsUpdate = new();
    private readonly ResumeTask _resume = new();

    public async Task<IReadOnlyList<DriverUpdate>> SearchAsync() =>
        await _windowsUpdate.SearchAsync(await new DriverScanner().ScanAsync(), await new DeviceProblemScanner().ScanAsync());

    public Task<IReadOnlyList<InstallResult>> InstallAsync(IReadOnlyList<DriverUpdate> updates, IProgress<InstallProgress> progress) =>
        _windowsUpdate.InstallAsync(updates, progress);

    public Task<InstallerState> GetInstallerStateAsync() => _windowsUpdate.GetInstallerStateAsync();

    public Task<(bool Success, string Message)> CreateRestorePointAsync() =>
        new RestorePointService().CreateAsync("DriverUpdater - antes de atualizar drivers");

    public Task<string> BackupAsync() => new BackupService().ExportAllAsync();

    public Task ScheduleResumeAsync(string arguments) => _resume.CreateAsync(
        Environment.ProcessPath ?? throw new InvalidOperationException("Caminho do programa desconhecido."), arguments);

    public Task CancelResumeAsync() => _resume.DeleteAsync();

    public async Task RestartAsync()
    {
        var (code, output) = await ResumeTask.RunAsync("shutdown.exe", "/r", "/t", "15", "/c", "Driver Updater: reiniciando para concluir os drivers.");
        if (code != 0) throw new InvalidOperationException($"shutdown falhou ({code}): {output.Trim()}");
    }

    public Task DelayAsync(TimeSpan time) => Task.Delay(time);
}
