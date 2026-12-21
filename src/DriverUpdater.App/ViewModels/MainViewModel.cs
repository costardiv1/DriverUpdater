using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriverUpdater.Core.Models;
using DriverUpdater.Core.Services;

namespace DriverUpdater.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly DriverScanner _scanner = new();
    private readonly DeviceProblemScanner _problemScanner = new();
    private readonly WindowsUpdateService _windowsUpdate = new();
    private readonly BackupService _backup = new();
    private readonly RestorePointService _restorePoint = new();
    private readonly HistoryService _history = new();
    private CancellationTokenSource? _cts;

    public ObservableCollection<InstalledDriver> Drivers { get; } = [];
    public ObservableCollection<ProblemDevice> ProblemDevices { get; } = [];
    public ObservableCollection<UpdateItem> Updates { get; } = [];
    public ObservableCollection<HistoryEntry> History { get; } = [];
    public ObservableCollection<string> Backups { get; } = [];
    public ObservableCollection<string> Log { get; } = [];
    public ICollectionView DriversView { get; }

    public bool IsAdmin { get; } = AdminHelper.IsRunningAsAdmin();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(SearchUpdatesCommand),
        nameof(InstallSelectedCommand), nameof(RestoreBackupCommand), nameof(CancelCommand))]
    private bool _isBusy;

    [ObservableProperty] private string _statusText = "Pronto.";
    [ObservableProperty] private bool _createSafetyNet = true;
    [ObservableProperty] private int _selectedTab;
    [ObservableProperty] private string _filterText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreBackupCommand))]
    private string? _selectedBackup;

    public string DriversSummary =>
        Drivers.Count == 0 ? "Nenhum escaneamento feito ainda."
        : $"{Drivers.Count} drivers · {Drivers.Count(d => d.AgeInYears > 3)} com mais de 3 anos · {Drivers.Count(d => !d.IsSigned)} não assinados";

    public string ProblemsTabHeader =>
        ProblemDevices.Count(d => !d.IsDisabled) is var n and > 0 ? $"Dispositivos com problema ({n})" : "Dispositivos com problema";

    public string ProblemsSummary
    {
        get
        {
            int driver = ProblemDevices.Count(d => d.IsDriverProblem);
            int disabled = ProblemDevices.Count(d => d.IsDisabled);
            int other = ProblemDevices.Count - driver - disabled;
            if (ProblemDevices.Count == 0) return "Nenhum dispositivo com problema. 👍";
            return $"{driver} com problema de driver · {other} com outro problema · {disabled} desativado(s)";
        }
    }

    public bool HasProblemDevices => ProblemDevices.Count > 0;

    public MainViewModel()
    {
        ProblemDevices.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(ProblemsTabHeader));
            OnPropertyChanged(nameof(ProblemsSummary));
            OnPropertyChanged(nameof(HasProblemDevices));
        };
        DriversView = CollectionViewSource.GetDefaultView(Drivers);
        DriversView.Filter = o => o is InstalledDriver d && MatchesFilter(d);
        Drivers.CollectionChanged += (_, _) => OnPropertyChanged(nameof(DriversSummary));
    }

    partial void OnFilterTextChanged(string value) => DriversView.Refresh();

    private bool MatchesFilter(InstalledDriver d)
    {
        if (string.IsNullOrWhiteSpace(FilterText)) return true;
        var f = FilterText.Trim();
        return Contains(d.DeviceName) || Contains(d.Manufacturer) || Contains(d.DeviceClass) || Contains(d.DriverProvider);
        bool Contains(string? s) => s?.Contains(f, StringComparison.OrdinalIgnoreCase) == true;
    }

    public async Task InitializeAsync()
    {
        if (!IsAdmin) AddLog("AVISO: o programa não está rodando como administrador. A instalação vai falhar.");
        await ReloadHistoryAsync();
        ReloadBackups();
        await ScanAsync();
    }

    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ScanAsync()
    {
        await RunBusyAsync("Escaneando drivers instalados...", async ct =>
        {
            await RefreshInventoryAsync(ct);
            AddLog($"Escaneamento concluído: {Drivers.Count} drivers, {ProblemDevices.Count(d => !d.IsDisabled)} dispositivo(s) com problema.");
            StatusText = DriversSummary;
            foreach (var p in ProblemDevices.Where(p => p.IsDriverProblem))
                AddLog($"Sem driver/com problema: {p.Name} — {p.ErrorDescription} [{p.PrimaryHardwareId}]");
        });
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task SearchUpdatesAsync()
    {
        if (Drivers.Count == 0) await ScanAsync();

        await RunBusyAsync("Consultando o Windows Update (pode levar alguns minutos)...", async ct =>
        {
            var found = await _windowsUpdate.SearchAsync(Drivers.ToList(), ProblemDevices.ToList(), ct);
            Updates.Clear();
            // As que corrigem dispositivos com problema aparecem primeiro.
            foreach (var u in found.OrderByDescending(u => u.FixesProblemDevice is not null))
                Updates.Add(new UpdateItem(u));
            int fixes = found.Count(u => u.FixesProblemDevice is not null);
            if (fixes > 0) AddLog($"{fixes} atualização(ões) corrigem dispositivos com problema.");
            int unresolved = ProblemDevices.Count(p => p.IsDriverProblem && found.All(u => u.FixesProblemDevice != p));
            if (unresolved > 0)
                AddLog($"{unresolved} dispositivo(s) com problema sem driver no Windows Update: veja a aba \"Dispositivos com problema\".");
            InstallSelectedCommand.NotifyCanExecuteChanged();

            AddLog(found.Count == 0
                ? "Nenhuma atualização de driver disponível no Windows Update."
                : $"{found.Count} atualização(ões) de driver disponível(is).");
            StatusText = found.Count == 0 ? "Seus drivers estão em dia (segundo o Windows Update)." : $"{found.Count} atualização(ões) encontrada(s).";
            SelectedTab = 2;
        });
    }

    private bool CanInstall() => !IsBusy && Updates.Count > 0;

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task InstallSelectedAsync()
    {
        var selected = Updates.Where(u => u.IsSelected).Select(u => u.Update).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Marque pelo menos uma atualização.", "Driver Updater");
            return;
        }

        var confirm = MessageBox.Show(
            $"Instalar {selected.Count} atualização(ões) de driver?" +
            (CreateSafetyNet ? "\n\nAntes será criado um ponto de restauração e um backup dos drivers atuais." : "\n\nATENÇÃO: sem ponto de restauração nem backup."),
            "Confirmar instalação", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        await RunBusyAsync("Preparando instalação...", async ct =>
        {
            string? backupFolder = null;
            if (CreateSafetyNet)
            {
                StatusText = "Criando ponto de restauração...";
                var (ok, msg) = await _restorePoint.CreateAsync("DriverUpdater - antes de atualizar drivers", ct);
                AddLog(msg);

                StatusText = "Fazendo backup dos drivers atuais...";
                try
                {
                    backupFolder = await _backup.ExportAllAsync(ct);
                    AddLog($"Backup salvo em {backupFolder}");
                    ReloadBackups();
                }
                catch (Exception ex)
                {
                    AddLog($"Falha no backup: {ex.Message}");
                    if (MessageBox.Show($"O backup falhou:\n{ex.Message}\n\nContinuar mesmo assim?", "Backup",
                            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                        return;
                }

                if (!ok && MessageBox.Show("Não foi possível criar o ponto de restauração. Continuar mesmo assim?", "Ponto de restauração",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;
            }

            var progress = new Progress<string>(m => { StatusText = m; AddLog(m); });
            var results = await _windowsUpdate.InstallAsync(selected, progress, ct);

            await _history.AppendAsync(results.Select(r => new HistoryEntry
            {
                Title = r.Update.Title,
                DeviceName = r.Update.MatchedDriver?.DeviceName ?? r.Update.DriverModel,
                PreviousVersion = r.Update.MatchedDriver?.DriverVersion,
                Outcome = r.Outcome,
                RebootRequired = r.RebootRequired,
                BackupFolder = backupFolder,
                Error = r.Error,
            }));
            await ReloadHistoryAsync();

            foreach (var r in results)
                AddLog($"{r.Outcome}: {r.Update.Title}{(r.Error is null ? "" : $" — {r.Error}")}");

            int ok2 = results.Count(r => r.Outcome is InstallOutcome.Succeeded or InstallOutcome.SucceededWithErrors);
            bool reboot = results.Any(r => r.RebootRequired);
            StatusText = $"{ok2} de {results.Count} instalada(s) com sucesso.";
            SelectedTab = 3;

            MessageBox.Show(StatusText + (reboot ? "\n\nÉ preciso reiniciar o computador para concluir." : ""),
                "Instalação concluída", MessageBoxButton.OK,
                ok2 == results.Count ? MessageBoxImage.Information : MessageBoxImage.Warning);

            // Remove da lista o que foi instalado e atualiza o inventário.
            foreach (var item in Updates.Where(u => results.Any(r => r.Update == u.Update && r.Outcome == InstallOutcome.Succeeded)).ToList())
                Updates.Remove(item);
            await RefreshInventoryAsync(ct);
        });
    }

    private async Task RefreshInventoryAsync(CancellationToken ct)
    {
        var driversTask = _scanner.ScanAsync(ct);
        var problemsTask = _problemScanner.ScanAsync(ct);
        var drivers = await driversTask;
        var problems = await problemsTask;

        Drivers.Clear();
        foreach (var d in drivers) Drivers.Add(d);
        ProblemDevices.Clear();
        foreach (var p in problems) ProblemDevices.Add(p);
    }

    [RelayCommand]
    private void CopyHardwareId(ProblemDevice? device)
    {
        if (device is null) return;
        var ids = device.HardwareIds.Count > 0 ? string.Join(Environment.NewLine, device.HardwareIds) : device.DeviceId ?? "";
        Clipboard.SetText(ids);
        StatusText = $"Hardware ID copiado: {device.PrimaryHardwareId}";
    }

    [RelayCommand]
    private void OpenDeviceManager() =>
        Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true });

    private bool CanRestore() => !IsBusy && SelectedBackup is not null;

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task RestoreBackupAsync()
    {
        if (SelectedBackup is not { } folder) return;
        if (MessageBox.Show($"Reinstalar todos os drivers do backup?\n\n{folder}", "Restaurar backup",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        await RunBusyAsync("Restaurando drivers do backup...", async ct =>
        {
            var output = await _backup.RestoreAsync(folder, ct);
            AddLog(output.Trim());
            StatusText = "Restauração concluída. Reinicie o computador se algum dispositivo não funcionar.";
            MessageBox.Show(StatusText, "Restaurar backup");
        });
    }

    [RelayCommand]
    private void OpenBackupFolder()
    {
        var folder = SelectedBackup ?? BackupService.DefaultBackupRoot;
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel()
    {
        _cts?.Cancel();
        AddLog("Cancelamento solicitado (a operação atual termina antes de parar).");
    }

    [RelayCommand]
    private void ToggleAll()
    {
        bool target = !Updates.All(u => u.IsSelected);
        foreach (var u in Updates) u.IsSelected = target;
    }

    private async Task RunBusyAsync(string status, Func<CancellationToken, Task> work)
    {
        IsBusy = true;
        StatusText = status;
        _cts = new CancellationTokenSource();
        try
        {
            await work(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            StatusText = "Operação cancelada.";
            AddLog(StatusText);
        }
        catch (Exception ex)
        {
            StatusText = "Erro: " + ex.Message;
            AddLog(StatusText);
            MessageBox.Show(ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            IsBusy = false;
            InstallSelectedCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task ReloadHistoryAsync()
    {
        var entries = await _history.LoadAsync();
        History.Clear();
        foreach (var e in entries.OrderByDescending(e => e.Timestamp)) History.Add(e);
    }

    private void ReloadBackups()
    {
        Backups.Clear();
        foreach (var b in BackupService.ListBackups()) Backups.Add(b);
        SelectedBackup ??= Backups.FirstOrDefault();
    }

    private void AddLog(string message) => Log.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {message}");
}
