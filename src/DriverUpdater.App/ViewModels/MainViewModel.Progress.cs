using System.Diagnostics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DriverUpdater.Core.Models;

namespace DriverUpdater.App.ViewModels;

/// <summary>Andamento das operações: tempo decorrido, progresso geral e de cada driver.</summary>
public sealed partial class MainViewModel
{
    private readonly Stopwatch _elapsed = new();
    private DispatcherTimer? _clock;
    private List<UpdateItem> _installing = [];

    [ObservableProperty] private bool _isInstalling;
    [ObservableProperty] private double _overallPercent;
    [ObservableProperty] private string _elapsedText = "";

    /// <summary>A seleção fica travada enquanto algo roda, para não mudar no meio da instalação.</summary>
    public bool CanEditSelection => !IsBusy;
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanEditSelection));

    private void StartClock()
    {
        _elapsed.Restart();
        ElapsedText = "";
        if (_clock is null)
        {
            _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clock.Tick += (_, _) =>
            {
                ElapsedText = Format(_elapsed.Elapsed);
                foreach (var item in _installing) item.Tick();
            };
        }
        _clock.Start();
    }

    internal static string Format(TimeSpan t) =>
        t.TotalMinutes < 1 ? $"{t.Seconds} s" : $"{(int)t.TotalMinutes} min {t.Seconds:00} s";

    internal void BeginInstallProgress(List<UpdateItem> items)
    {
        _installing = items;
        foreach (var item in Updates) item.ResetProgress(willInstall: items.Contains(item));
        OverallPercent = 0;
        IsInstalling = true;
    }

    private void EndInstallProgress()
    {
        _clock?.Stop();
        // Quem ficou na fila (a operação parou antes) volta ao normal; quem falhou continua mostrando o motivo.
        foreach (var item in Updates.Where(u => !u.IsFinished)) item.ResetProgress(willInstall: false);
        _installing = [];
        IsInstalling = false;
    }

    internal void OnInstallProgress(InstallProgress p)
    {
        var item = _installing.FirstOrDefault(i => ReferenceEquals(i.Update, p.Update));
        if (item is null) return;

        bool newStage = item.Stage != p.Stage;
        item.Apply(p);
        OverallPercent = _installing.Average(i => i.OverallShare) * 100;
        if (!newStage) return;

        int position = Math.Min(_installing.Count(i => i.IsFinished) + 1, _installing.Count);
        if (_cts?.IsCancellationRequested != true)
            StatusText = $"Driver {position} de {_installing.Count}: {item.DeviceName}";
        AddLog($"{item.StageText}: {item.Title}");
    }

    private Progress<int> BackupProgress() => new(n =>
    {
        if (IsBusy && n > 0 && _cts?.IsCancellationRequested != true)
            StatusText = n == 1 ? "Fazendo backup: 1 driver copiado" : $"Fazendo backup: {n} drivers copiados";
    });
}
