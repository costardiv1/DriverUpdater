using System.Runtime.InteropServices;
using DriverUpdater.Core.Models;

namespace DriverUpdater.Core.Services;

/// <summary>
/// Procura e instala atualizações de driver pelo Windows Update Agent (WUA), via COM.
/// Usa <c>dynamic</c> para não depender de uma referência ao WUApiLib na compilação.
/// </summary>
public sealed class WindowsUpdateService
{
    private const string ClientId = "DriverUpdater";
    private const int ServerSelectionWindowsUpdate = 2; // ssWindowsUpdate (ignora WSUS da empresa)

    /// <summary>Busca drivers não instalados oferecidos pelo Windows Update. Pode levar alguns minutos.</summary>
    public Task<IReadOnlyList<DriverUpdate>> SearchAsync(
        IReadOnlyList<InstalledDriver> installed, IReadOnlyList<ProblemDevice>? problemDevices = null,
        CancellationToken ct = default) =>
        RunStaAsync<IReadOnlyList<DriverUpdate>>(() =>
        {
            dynamic session = CreateCom("Microsoft.Update.Session");
            session.ClientApplicationID = ClientId;

            dynamic searcher = session.CreateUpdateSearcher();
            searcher.ServerSelection = ServerSelectionWindowsUpdate;
            searcher.Online = true;

            dynamic result = searcher.Search("IsInstalled=0 and Type='Driver'");
            dynamic updates = result.Updates;

            var list = new List<DriverUpdate>();
            int count = updates.Count;
            for (int i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                dynamic u = updates[i];

                var update = new DriverUpdate
                {
                    UpdateId = (string)u.Identity.UpdateID,
                    Title = (string)u.Title,
                    DriverModel = TryGet<string>(() => u.DriverModel),
                    DriverManufacturer = TryGet<string>(() => u.DriverManufacturer),
                    DriverClass = TryGet<string>(() => u.DriverClass),
                    DriverHardwareId = TryGet<string>(() => u.DriverHardwareID),
                    DriverDate = TryGet<DateTime?>(() => (DateTime)u.DriverVerDate),
                    DownloadSizeBytes = TryGet<long>(() => Convert.ToInt64(u.MaxDownloadSize)),
                };
                update.MatchedDriver = FindMatch(update, installed);
                update.FixesProblemDevice = FindProblemMatch(update, problemDevices ?? []);
                list.Add(update);
            }
            return list;
        });

    /// <summary>Baixa e instala as atualizações, uma por vez, reportando o progresso.</summary>
    public Task<IReadOnlyList<InstallResult>> InstallAsync(
        IReadOnlyList<DriverUpdate> toInstall, IProgress<string>? progress = null, CancellationToken ct = default) =>
        RunStaAsync<IReadOnlyList<InstallResult>>(() =>
        {
            dynamic session = CreateCom("Microsoft.Update.Session");
            session.ClientApplicationID = ClientId;
            dynamic searcher = session.CreateUpdateSearcher();
            searcher.ServerSelection = ServerSelectionWindowsUpdate;
            searcher.Online = true;
            var results = new List<InstallResult>();

            foreach (var update in toInstall)
            {
                if (ct.IsCancellationRequested)
                {
                    results.Add(new InstallResult(update, InstallOutcome.Aborted, false, "Cancelado pelo usuário"));
                    continue;
                }

                try
                {
                    // Objetos COM não podem atravessar threads STA, então procuramos a atualização de novo pelo ID.
                    progress?.Report($"Localizando: {update.Title}");
                    dynamic found = searcher.Search($"UpdateID='{update.UpdateId}'").Updates;
                    if ((int)found.Count == 0)
                    {
                        results.Add(new InstallResult(update, InstallOutcome.Failed, false, "Atualização não está mais disponível"));
                        continue;
                    }
                    dynamic u = found[0];
                    if (!(bool)u.EulaAccepted) u.AcceptEula();

                    dynamic coll = CreateCom("Microsoft.Update.UpdateColl");
                    coll.Add(u);

                    progress?.Report($"Baixando: {update.Title}");
                    dynamic downloader = session.CreateUpdateDownloader();
                    downloader.Updates = coll;
                    dynamic dl = downloader.Download();
                    var dlOutcome = MapResultCode((int)dl.ResultCode);
                    if (dlOutcome is InstallOutcome.Failed or InstallOutcome.Aborted)
                    {
                        results.Add(new InstallResult(update, dlOutcome, false, $"Falha no download (código {(int)dl.ResultCode})"));
                        continue;
                    }

                    progress?.Report($"Instalando: {update.Title}");
                    dynamic installer = session.CreateUpdateInstaller();
                    installer.Updates = coll;
                    dynamic ir = installer.Install();

                    var outcome = MapResultCode((int)ir.ResultCode);
                    bool reboot = (bool)ir.RebootRequired;
                    results.Add(new InstallResult(update, outcome, reboot,
                        outcome == InstallOutcome.Failed ? $"HRESULT 0x{(int)ir.GetUpdateResult(0).HResult:X8}" : null));
                }
                catch (COMException ex)
                {
                    results.Add(new InstallResult(update, InstallOutcome.Failed, false, $"{ex.Message} (0x{ex.HResult:X8})"));
                }
                catch (Exception ex)
                {
                    results.Add(new InstallResult(update, InstallOutcome.Failed, false, ex.Message));
                }
            }
            return results;
        });

    /// <summary>Tenta associar a atualização a um dispositivo instalado: primeiro por Hardware ID, depois por nome.</summary>
    internal static InstalledDriver? FindMatch(DriverUpdate update, IReadOnlyList<InstalledDriver> installed)
    {
        if (!string.IsNullOrWhiteSpace(update.DriverHardwareId))
        {
            var byHwId = installed.FirstOrDefault(d => HardwareIdMatches(d.HardwareId, update.DriverHardwareId));
            if (byHwId is not null) return byHwId;
        }

        if (!string.IsNullOrWhiteSpace(update.DriverModel))
        {
            return installed.FirstOrDefault(d =>
                d.DeviceName.Equals(update.DriverModel, StringComparison.OrdinalIgnoreCase));
        }
        return null;
    }

    /// <summary>
    /// Procura um dispositivo com problema que a atualização resolva. Compara o Hardware ID da atualização
    /// com todos os Hardware IDs e Compatible IDs do dispositivo (o Windows usa os dois para escolher o driver).
    /// </summary>
    internal static ProblemDevice? FindProblemMatch(DriverUpdate update, IReadOnlyList<ProblemDevice> devices)
    {
        if (string.IsNullOrWhiteSpace(update.DriverHardwareId)) return null;
        return devices
            .Where(d => !d.IsDisabled)
            .FirstOrDefault(d => d.HardwareIds.Concat(d.CompatibleIds)
                .Any(id => HardwareIdMatches(id, update.DriverHardwareId)));
    }

    /// <summary>IDs iguais, ou um é a versão menos específica do outro (PCI\VEN_8086&amp;DEV_A0F0 x PCI\VEN_8086&amp;DEV_A0F0&amp;SUBSYS_...).</summary>
    internal static bool HardwareIdMatches(string? deviceId, string? updateId)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(updateId)) return false;
        if (deviceId.Equals(updateId, StringComparison.OrdinalIgnoreCase)) return true;
        // Só conta como prefixo se o corte cair num separador, para PCI\VEN_8086&DEV_A0F não casar com DEV_A0F0.
        return IsPrefixAtBoundary(deviceId, updateId) || IsPrefixAtBoundary(updateId, deviceId);

        static bool IsPrefixAtBoundary(string longer, string prefix) =>
            longer.Length > prefix.Length &&
            longer.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            longer[prefix.Length] is '&' or '\\';
    }

    private static InstallOutcome MapResultCode(int code) => code switch
    {
        2 => InstallOutcome.Succeeded,           // orcSucceeded
        3 => InstallOutcome.SucceededWithErrors, // orcSucceededWithErrors
        4 => InstallOutcome.Failed,              // orcFailed
        5 => InstallOutcome.Aborted,             // orcAborted
        _ => InstallOutcome.Unknown,
    };

    private static dynamic CreateCom(string progId)
    {
        var type = Type.GetTypeFromProgID(progId)
                   ?? throw new PlatformNotSupportedException($"Componente COM '{progId}' não encontrado.");
        return Activator.CreateInstance(type)!;
    }

    private static T? TryGet<T>(Func<T> getter)
    {
        try { return getter(); } catch { return default; }
    }

    /// <summary>
    /// O WUA funciona melhor numa thread STA dedicada. Todos os objetos COM de uma operação
    /// são criados e usados nessa mesma thread.
    /// </summary>
    private static Task<T> RunStaAsync<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(work()); }
            catch (OperationCanceledException) { tcs.SetCanceled(); }
            catch (Exception ex) { tcs.SetException(ex); }
        }) { IsBackground = true, Name = "WUA" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
