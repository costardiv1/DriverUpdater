using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DriverUpdater.App.ViewModels;

/// <summary>Ordem das páginas no menu lateral (índice de <see cref="MainViewModel.SelectedTab"/>).</summary>
public static class Page
{
    public const int Overview = 0, Updates = 1, Drivers = 2, Problems = 3, Backups = 4, History = 5;
}

/// <summary>Textos e números da página "Visão geral".</summary>
public sealed partial class MainViewModel
{
    /// <summary>Já houve uma busca no Windows Update? Antes disso não dá para dizer que está tudo em dia.</summary>
    [ObservableProperty] private bool _hasSearched;
    [ObservableProperty] private DateTime? _lastScan;

    /// <summary>Versão definida na publicação (-p:Version). O .NET acrescenta "+commit" no fim, que não interessa aqui.</summary>
    public string VersionText { get; } = "v" +
        (typeof(MainViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?");

    public int DriverCount => Drivers.Count;
    public int UpdateCount => Updates.Count;
    public int ProblemCount => ProblemDevices.Count(d => !d.IsDisabled);
    public int SelectedCount => Updates.Count(u => u.IsSelected);
    public bool HasUpdates => Updates.Count > 0;
    public string UpdateCountText => HasSearched ? UpdateCount.ToString() : "—";
    public string LastScanText => LastScan is { } d ? d.ToString("dd/MM/yyyy HH:mm") : "—";
    public string InstallButtonText => SelectedCount > 0 ? $"Instalar ({SelectedCount})" : "Instalar";

    public string Headline =>
        HasUpdates ? (UpdateCount == 1 ? "1 atualização disponível" : $"{UpdateCount} atualizações disponíveis")
        : HasSearched ? "Seus drivers estão em dia"
        : "Procure por drivers novos";

    public string Subheadline
    {
        get
        {
            if (!HasUpdates)
                return HasSearched
                    ? "O Windows Update não tem nada novo para este PC."
                    : "A busca usa o Windows Update e pode levar alguns minutos.";
            return Updates.Count(u => u.FixesProblem) switch
            {
                0 => "Você escolhe o que instalar.",
                1 => "Uma delas corrige um dispositivo com problema.",
                var n => $"{n} delas corrigem dispositivos com problema.",
            };
        }
    }

    public string UpdatesEmptyText => HasSearched
        ? "Nenhuma atualização disponível."
        : "Nenhuma busca feita ainda.";

    partial void OnHasSearchedChanged(bool value) => RefreshOverview();
    partial void OnLastScanChanged(DateTime? value) => OnPropertyChanged(nameof(LastScanText));

    private void WireOverview()
    {
        Drivers.CollectionChanged += (_, _) => RefreshOverview();
        ProblemDevices.CollectionChanged += (_, _) => RefreshOverview();
        Updates.CollectionChanged += (_, e) =>
        {
            foreach (UpdateItem item in e.NewItems ?? Array.Empty<UpdateItem>())
                item.PropertyChanged += (_, _) => RefreshSelection();
            RefreshOverview();
            RefreshSelection();
        };
    }

    private void RefreshOverview()
    {
        foreach (var name in new[]
                 {
                     nameof(DriverCount), nameof(UpdateCount), nameof(ProblemCount), nameof(HasUpdates),
                     nameof(UpdateCountText), nameof(Headline), nameof(Subheadline), nameof(UpdatesEmptyText),
                 })
            OnPropertyChanged(name);
        InstallAllCommand.NotifyCanExecuteChanged();
    }

    private void RefreshSelection()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(InstallButtonText));
        InstallSelectedCommand.NotifyCanExecuteChanged();
    }

    private bool CanInstallAll() => !IsBusy && HasUpdates;

    [RelayCommand(CanExecute = nameof(CanInstallAll))]
    private async Task InstallAllAsync()
    {
        foreach (var u in Updates) u.IsSelected = true;
        await InstallSelectedAsync();
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task BackupNowAsync()
    {
        await RunBusyAsync("Fazendo backup dos drivers atuais...", async ct =>
        {
            var folder = await _backup.ExportAllAsync(BackupProgress(), ct);
            ReloadBackups();
            SelectedBackup = folder;
            AddLog($"Backup salvo em {folder}");
            StatusText = "Backup concluído.";
            SelectedTab = Page.Backups;
        });
    }

    [RelayCommand]
    private void GoTo(string page) => SelectedTab = int.Parse(page);
}
