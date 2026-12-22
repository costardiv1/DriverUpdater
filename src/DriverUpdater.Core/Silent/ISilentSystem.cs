using DriverUpdater.Core.Models;

namespace DriverUpdater.Core.Silent;

public enum InstallerState { Ready, Busy, RestartFirst }

/// <summary>O que o modo silencioso precisa do Windows. Separado para a lógica poder ser testada.</summary>
public interface ISilentSystem
{
    Task<IReadOnlyList<DriverUpdate>> SearchAsync();
    Task<IReadOnlyList<InstallResult>> InstallAsync(IReadOnlyList<DriverUpdate> updates, IProgress<InstallProgress> progress);
    Task<InstallerState> GetInstallerStateAsync();
    Task<(bool Success, string Message)> CreateRestorePointAsync();
    Task<string> BackupAsync();
    Task ScheduleResumeAsync(string arguments);
    Task CancelResumeAsync();
    Task RestartAsync();
    Task DelayAsync(TimeSpan time);
}
