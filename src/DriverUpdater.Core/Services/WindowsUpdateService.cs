using System.Runtime.InteropServices;
using DriverUpdater.Core.Models;
using DriverUpdater.Core.Silent;

namespace DriverUpdater.Core.Services;

/// <summary>
/// Procura e instala atualizações de driver pelo Windows Update Agent (WUA), via COM.
/// Usa <c>dynamic</c> para não depender de uma referência ao WUApiLib na compilação.
/// </summary>
public sealed class WindowsUpdateService
{
    private const string ClientId = "VCDU";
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

    /// <summary>Baixa e instala as atualizações, uma por vez, informando o andamento de cada uma.</summary>
    public Task<IReadOnlyList<InstallResult>> InstallAsync(
        IReadOnlyList<DriverUpdate> toInstall, IProgress<InstallProgress>? progress = null, CancellationToken ct = default) =>
        RunStaAsync<IReadOnlyList<InstallResult>>(() =>
        {
            dynamic session = CreateCom("Microsoft.Update.Session");
            session.ClientApplicationID = ClientId;
            dynamic searcher = session.CreateUpdateSearcher();
            searcher.ServerSelection = ServerSelectionWindowsUpdate;

            var results = new List<InstallResult>();
            foreach (var update in toInstall)
            {
                InstallResult result;
                try
                {
                    result = ct.IsCancellationRequested
                        ? new InstallResult(update, InstallOutcome.Aborted, false, "Cancelado pelo usuário")
                        : InstallOne(session, searcher, update, progress, ct);
                }
                catch (COMException ex)
                {
                    result = new InstallResult(update, InstallOutcome.Failed, false, $"{ex.Message} (0x{ex.HResult:X8})");
                }
                catch (Exception ex)
                {
                    result = new InstallResult(update, InstallOutcome.Failed, false, ex.Message);
                }
                results.Add(result);
                progress?.Report(new InstallProgress(update, InstallStage.Finished) { Result = result });
            }
            return results;
        });

    /// <summary>O instalador do Windows Update está livre, ocupado ou esperando uma reinicialização?</summary>
    public Task<InstallerState> GetInstallerStateAsync() => RunStaAsync(() =>
    {
        dynamic session = CreateCom("Microsoft.Update.Session");
        dynamic installer = session.CreateUpdateInstaller();
        if ((bool)installer.IsBusy) return InstallerState.Busy;
        return (bool)installer.RebootRequiredBeforeInstallation ? InstallerState.RestartFirst : InstallerState.Ready;
    });

    private static InstallResult InstallOne(dynamic session, dynamic searcher, DriverUpdate update,
        IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        progress?.Report(new InstallProgress(update, InstallStage.Locating));
        object? found = Locate(searcher, update.UpdateId);
        if (found is null)
            return new InstallResult(update, InstallOutcome.Failed, false, "Atualização não está mais disponível");
        dynamic u = found;
        if (!(bool)u.EulaAccepted) u.AcceptEula();

        dynamic coll = CreateCom("Microsoft.Update.UpdateColl");
        coll.Add(u);

        progress?.Report(new InstallProgress(update, InstallStage.Downloading) { BytesTotal = update.DownloadSizeBytes });
        dynamic downloader = session.CreateUpdateDownloader();
        downloader.Updates = coll;
        dynamic download = Download(downloader, update, progress, ct);
        InstallOutcome downloaded = MapResultCode((int)download.ResultCode);
        if (downloaded is InstallOutcome.Failed or InstallOutcome.Aborted)
            return new InstallResult(update, downloaded, false,
                downloaded == InstallOutcome.Aborted ? "Cancelado pelo usuário" : $"Falha no download (0x{(int)download.HResult:X8})");
        if (ct.IsCancellationRequested)
            return new InstallResult(update, InstallOutcome.Aborted, false, "Cancelado pelo usuário");

        progress?.Report(new InstallProgress(update, InstallStage.Installing));
        dynamic installer = session.CreateUpdateInstaller();
        installer.Updates = coll;
        dynamic installed = Install(installer, update, progress);
        InstallOutcome outcome = MapResultCode((int)installed.ResultCode);
        return new InstallResult(update, outcome, (bool)installed.RebootRequired,
            outcome == InstallOutcome.Failed ? $"HRESULT 0x{(int)installed.GetUpdateResult(0).HResult:X8}" : null);
    }

    /// <summary>
    /// Objetos COM não podem atravessar threads STA, então procuramos a atualização de novo pelo ID.
    /// O resultado da busca anterior fica em cache no Windows, por isso tentamos primeiro sem internet, que é bem mais rápido.
    /// </summary>
    private static object? Locate(dynamic searcher, string updateId)
    {
        foreach (bool online in new[] { false, true })
        {
            try
            {
                searcher.Online = online;
                dynamic updates = searcher.Search($"UpdateID='{updateId}'").Updates;
                if ((int)updates.Count > 0) return updates[0];
            }
            catch (COMException) when (!online) { /* sem cache: tenta pela internet */ }
        }
        return null;
    }

    private static object Download(dynamic downloader, DriverUpdate update, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        dynamic job;
        try { job = BeginDownload(downloader); }
        catch (Exception) { return downloader.Download(); } // sem andamento, mas ainda funciona

        bool aborting = false;
        while (!(bool)job.IsCompleted)
        {
            if (ct.IsCancellationRequested && !aborting) { job.RequestAbort(); aborting = true; }
            var now = TryGet<InstallProgress>(() =>
            {
                dynamic p = job.GetProgress();
                long total = Convert.ToInt64(p.TotalBytesToDownload);
                return new InstallProgress(update, InstallStage.Downloading)
                {
                    Percent = (int)p.PercentComplete,
                    BytesDone = Convert.ToInt64(p.TotalBytesDownloaded),
                    BytesTotal = total > 0 ? total : update.DownloadSizeBytes,
                };
            });
            if (now is not null) progress?.Report(now);
            Wait();
        }
        return downloader.EndDownload(job);
    }

    /// <summary>A instalação de um driver nunca é interrompida no meio: cancelar vale a partir do próximo.</summary>
    private static object Install(dynamic installer, DriverUpdate update, IProgress<InstallProgress>? progress)
    {
        dynamic job;
        try { job = BeginInstall(installer); }
        catch (Exception) { return installer.Install(); }

        while (!(bool)job.IsCompleted)
        {
            int percent = TryGet<int>(() => (int)job.GetProgress().PercentComplete);
            progress?.Report(new InstallProgress(update, InstallStage.Installing) { Percent = percent > 0 ? percent : null });
            Wait();
        }
        return installer.EndInstall(job);
    }

    internal static object BeginDownload(object downloader) => Begin(downloader, "BeginDownload");
    internal static object BeginInstall(object installer) => Begin(installer, "BeginInstall");

    private static object Begin(object target, string method)
    {
        var callbacks = new WuaCallbacks();
        try
        {
            return target.GetType().InvokeMember(method, System.Reflection.BindingFlags.InvokeMethod, null, target,
                [new UnknownWrapper(callbacks), new UnknownWrapper(callbacks), ClientId])!;
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }

    /// <summary>Join, ao contrário de Sleep, continua atendendo chamadas COM na thread STA.</summary>
    private static void Wait() => Thread.CurrentThread.Join(250);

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
    /// Procura um dispositivo com problema que a atualização resolva. O dispositivo já lista todos os IDs que aceita,
    /// do mais específico ao mais genérico, então o ID precisa ser igual a um deles. Comparar por prefixo aqui faria
    /// o ID genérico PCI\VEN_8086 casar com qualquer driver da Intel.
    /// </summary>
    internal static ProblemDevice? FindProblemMatch(DriverUpdate update, IReadOnlyList<ProblemDevice> devices)
    {
        if (string.IsNullOrWhiteSpace(update.DriverHardwareId)) return null;
        return devices
            .Where(d => !d.IsDisabled)
            .FirstOrDefault(d => d.HardwareIds.Concat(d.CompatibleIds)
                .Contains(update.DriverHardwareId, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>IDs iguais, ou um é a versão menos específica do outro (PCI\VEN_8086&amp;DEV_A0F0 x PCI\VEN_8086&amp;DEV_A0F0&amp;SUBSYS_...).</summary>
    internal static bool HardwareIdMatches(string? deviceId, string? updateId)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(updateId)) return false;
        if (deviceId.Equals(updateId, StringComparison.OrdinalIgnoreCase)) return true;
        return IsPrefixAtBoundary(deviceId, updateId) || (NamesModel(deviceId) && IsPrefixAtBoundary(updateId, deviceId));

        // Só conta como prefixo se o corte cair num separador, para DEV_A0F não casar com DEV_A0F0.
        static bool IsPrefixAtBoundary(string longer, string prefix) =>
            longer.Length > prefix.Length &&
            longer.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            longer[prefix.Length] is '&' or '\\';

        // Um ID só com o fabricante não identifica o dispositivo.
        static bool NamesModel(string id) =>
            id.Contains("DEV_", StringComparison.OrdinalIgnoreCase) || id.Contains("PID_", StringComparison.OrdinalIgnoreCase);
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

    private static readonly SemaphoreSlim StaGate = new(1, 1);

    /// <summary>
    /// O WUA funciona melhor numa thread STA dedicada. Todos os objetos COM de uma operação
    /// são criados e usados nessa mesma thread. O .NET compartilha alguns desses objetos entre threads e os
    /// libera quando a thread acaba; por isso só há uma operação por vez, e a próxima espera a thread anterior sair.
    /// </summary>
    private static async Task<T> RunStaAsync<T>(Func<T> work)
    {
        await StaGate.WaitAsync().ConfigureAwait(false);
        try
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
            try { return await tcs.Task.ConfigureAwait(false); }
            finally { await Task.Run(thread.Join).ConfigureAwait(false); }
        }
        finally { StaGate.Release(); }
    }
}
