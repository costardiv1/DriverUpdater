using DriverUpdater.Core.Models;

namespace DriverUpdater.Core.Silent;

/// <summary>Procura e instala todos os drivers sem interface, continuando depois de reiniciar quando preciso.</summary>
public sealed class SilentRunner(ISilentSystem system, SilentOptions options, Action<string> log)
{
    public const int Success = 0, Failure = 1, InvalidArguments = 2, RestartRequired = 3010;

    private const int SearchAttempts = 10;
    private static readonly TimeSpan SearchRetry = TimeSpan.FromSeconds(30);
    private const int BusyChecks = 40;
    private static readonly TimeSpan BusyRetry = TimeSpan.FromSeconds(30);

    private SilentOptions _options = options;

    public async Task<int> RunAsync()
    {
        await TryAsync("remover a continuação agendada", system.CancelResumeAsync);

        var installed = new HashSet<string>();
        bool backedUp = false, failed = false;

        // Um driver instalado (o do chipset, por exemplo) pode revelar outros dispositivos, então procura de novo.
        for (; _options.Round <= SilentOptions.MaxRounds; _options = _options with { Round = _options.Round + 1 })
        {
            log($"Rodada {_options.Round} de {SilentOptions.MaxRounds}: procurando drivers.");
            var found = await SearchAsync();
            if (found is null) return Failure;

            // O Windows Update às vezes oferece de novo o que acabou de ser instalado.
            var updates = found.Where(u => !installed.Contains(u.UpdateId)).ToList();
            log(updates.Count == 0 ? "Nenhum driver para instalar." : $"{updates.Count} driver(s) para instalar.");
            if (updates.Count == 0) return failed ? Failure : Success;

            switch (await WaitForInstallerAsync())
            {
                case InstallerState.RestartFirst:
                    log("O Windows precisa reiniciar antes de instalar mais drivers.");
                    return await FinishWithRestartAsync();
                case InstallerState.Busy:
                    log("O Windows Update continuou ocupado por muito tempo. Desistindo.");
                    return Failure;
            }

            if (!_options.NoBackup && !backedUp && _options.Round == 1) await BackupAsync();
            backedUp = true;

            var results = await system.InstallAsync(updates, new StageLog(log));
            foreach (var r in results)
            {
                log($"{Describe(r.Outcome)}: {r.Update.Title}{(r.Error is null ? "" : $" ({r.Error})")}");
                if (Worked(r)) installed.Add(r.Update.UpdateId);
            }
            int ok = results.Count(Worked);
            failed = ok < results.Count;
            log($"{ok} de {results.Count} instalado(s).");

            if (results.Any(r => r.RebootRequired)) return await FinishWithRestartAsync();
            if (ok == 0) return Failure;
        }

        log("Limite de rodadas atingido.");
        return failed ? Failure : Success;
    }

    private static bool Worked(InstallResult r) =>
        r.Outcome is InstallOutcome.Succeeded or InstallOutcome.SucceededWithErrors;

    /// <summary>Logo depois da instalação do Windows a rede pode demorar a subir, por isso insiste.</summary>
    private async Task<IReadOnlyList<DriverUpdate>?> SearchAsync()
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return await system.SearchAsync(); }
            catch (Exception ex)
            {
                log($"Busca falhou ({attempt} de {SearchAttempts}): {ex.Message.Trim()} (0x{ex.HResult:X8})");
                if (attempt == SearchAttempts) return null;
                await system.DelayAsync(SearchRetry);
            }
        }
    }

    /// <summary>O próprio Windows Update pode estar instalando algo; duas instalações ao mesmo tempo falham.</summary>
    private async Task<InstallerState> WaitForInstallerAsync()
    {
        for (int check = 1; ; check++)
        {
            var state = await system.GetInstallerStateAsync();
            if (state != InstallerState.Busy || check == BusyChecks) return state;
            if (check == 1) log("O Windows Update está instalando outra coisa. Esperando terminar.");
            await system.DelayAsync(BusyRetry);
        }
    }

    private async Task BackupAsync()
    {
        await TryAsync("criar o ponto de restauração", async () => log((await system.CreateRestorePointAsync()).Message));
        await TryAsync("fazer o backup", async () => log($"Backup salvo em {await system.BackupAsync()}"));
    }

    private async Task<int> FinishWithRestartAsync()
    {
        if (!_options.Restart)
        {
            log("Reinicie o computador para concluir.");
            return RestartRequired;
        }

        if (_options.Round < SilentOptions.MaxRounds)
        {
            if (await TryAsync("agendar a continuação", () => system.ScheduleResumeAsync(_options.ArgumentsForNextRound())))
                log("A próxima rodada começa sozinha depois de reiniciar.");
        }
        else log("Última rodada: nada mais será instalado depois de reiniciar.");

        log("Reiniciando em 15 segundos.");
        await TryAsync("reiniciar", system.RestartAsync);
        return RestartRequired;
    }

    private async Task<bool> TryAsync(string what, Func<Task> action)
    {
        try { await action(); return true; }
        catch (Exception ex)
        {
            log($"Não foi possível {what}: {ex.Message.Trim()}");
            return false;
        }
    }

    private static string Describe(InstallOutcome outcome) => outcome switch
    {
        InstallOutcome.Succeeded => "Instalado",
        InstallOutcome.SucceededWithErrors => "Instalado com avisos",
        InstallOutcome.Aborted => "Cancelado",
        _ => "Falhou",
    };

    /// <summary>Registra só a troca de etapa, não cada porcentagem.</summary>
    private sealed class StageLog(Action<string> log) : IProgress<InstallProgress>
    {
        private (DriverUpdate?, InstallStage) _last;

        public void Report(InstallProgress p)
        {
            if (_last == (p.Update, p.Stage)) return;
            _last = (p.Update, p.Stage);
            if (p.Stage == InstallStage.Downloading) log($"Baixando: {p.Update.Title}");
            if (p.Stage == InstallStage.Installing) log($"Instalando: {p.Update.Title}");
        }
    }
}
