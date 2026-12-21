using System.Diagnostics;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using DriverUpdater.Core.Models;

namespace DriverUpdater.App.ViewModels;

/// <summary>Linha da lista de atualizações: seleção e andamento da instalação.</summary>
public sealed partial class UpdateItem(DriverUpdate update) : ObservableObject
{
    private readonly Stopwatch _stageTime = new();
    private InstallProgress? _progress;

    public DriverUpdate Update { get; } = update;

    [ObservableProperty] private bool _isSelected = true;

    // O Windows Update coloca a data no meio do título ("INTEL - System - 10/3/2016 12:00:00 AM - 10.1.1.38").
    public string Title { get; } = DateInTitle().Replace(update.Title, "");
    public string DeviceName =>
        Update.MatchedDriver?.DeviceName ?? Update.FixesProblemDevice?.Name ?? Update.DriverModel ?? "(não identificado)";
    public bool FixesProblem => Update.FixesProblemDevice is not null;
    public string? FixesProblemText => Update.FixesProblemDevice is { } p ? $"Corrige: {p.ErrorDescription}" : null;
    public string Size => Update.DownloadSizeText;

    /// <summary>"05/02/2021 → 11/11/2024", ou só a data nova quando não há driver instalado.</summary>
    public string DateChange => (Update.MatchedDriver, Update.DriverDate) switch
    {
        ({ HasPlaceholderDate: true }, { } b) => $"Genérico  →  {b:dd/MM/yyyy}",
        ({ DriverDate: { } a }, { } b) => $"{a:dd/MM/yyyy}  →  {b:dd/MM/yyyy}",
        (_, { } b) => $"{b:dd/MM/yyyy}",
        _ => "",
    };

    // ---- Andamento ----

    /// <summary>Faz parte da instalação em curso (ou acabou de fazer): mostra o andamento no lugar das datas.</summary>
    [ObservableProperty] private bool _showProgress;

    public InstallStage Stage => _progress?.Stage ?? InstallStage.Waiting;
    public bool IsFinished => Stage == InstallStage.Finished;
    public bool IsActive => ShowProgress && Stage is not (InstallStage.Waiting or InstallStage.Finished);
    public bool IsIndeterminate => IsActive && _progress?.Percent is null;
    public double Percent => IsFinished ? 100 : _progress?.Percent ?? 0;
    public InstallOutcome? Outcome => _progress?.Result?.Outcome;

    public string StageText => Stage switch
    {
        InstallStage.Waiting => "Na fila",
        InstallStage.Locating => "Preparando",
        InstallStage.Downloading => "Baixando",
        InstallStage.Installing => "Instalando",
        _ => Outcome switch
        {
            InstallOutcome.Succeeded => "Instalado",
            InstallOutcome.SucceededWithErrors => "Instalado com avisos",
            InstallOutcome.Aborted => "Cancelado",
            _ => "Falhou",
        },
    };

    public string StageDetail
    {
        get
        {
            if (!IsActive || _progress is not { } p) return "";
            string time = MainViewModel.Format(_stageTime.Elapsed);
            if (p.Stage == InstallStage.Downloading && p.BytesDone > 0 && p.BytesTotal > 0)
                return $"{Mb(p.BytesDone)} de {Mb(p.BytesTotal)} MB";
            return p.Percent is { } pct ? $"{pct}%  ·  {time}" : time;
            static string Mb(long b) => (b / 1048576.0).ToString("0.0");
        }
    }

    /// <summary>Quanto deste driver já foi feito, de 0 a 1: metade é o download, metade é a instalação.</summary>
    public double OverallShare => Stage switch
    {
        InstallStage.Downloading => (_progress?.Percent ?? 0) / 200.0,
        InstallStage.Installing => 0.5 + (_progress?.Percent ?? 0) / 200.0,
        InstallStage.Finished => 1,
        _ => 0,
    };

    public void ResetProgress(bool willInstall)
    {
        _progress = null;
        _stageTime.Reset();
        ShowProgress = willInstall;
        NotifyProgress();
    }

    public void Apply(InstallProgress p)
    {
        if (p.Stage != Stage) _stageTime.Restart();
        _progress = p;
        NotifyProgress();
    }

    public void Tick()
    {
        if (IsActive) OnPropertyChanged(nameof(StageDetail));
    }

    private void NotifyProgress()
    {
        foreach (var name in new[]
                 {
                     nameof(Stage), nameof(IsFinished), nameof(IsActive), nameof(IsIndeterminate), nameof(Percent),
                     nameof(Outcome), nameof(StageText), nameof(StageDetail),
                 })
            OnPropertyChanged(name);
    }

    [GeneratedRegex(@" - \d{1,2}/\d{1,2}/\d{4} 12:00:00 AM(?= - |$)")]
    private static partial Regex DateInTitle();
}
