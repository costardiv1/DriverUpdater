using CommunityToolkit.Mvvm.ComponentModel;
using DriverUpdater.Core.Models;

namespace DriverUpdater.App.ViewModels;

/// <summary>Linha da lista de atualizações, com checkbox de seleção.</summary>
public sealed partial class UpdateItem(DriverUpdate update) : ObservableObject
{
    public DriverUpdate Update { get; } = update;

    [ObservableProperty]
    private bool _isSelected = true;

    public string Title => Update.Title;
    public string? Manufacturer => Update.DriverManufacturer;
    public string? DriverClass => Update.DriverClass;
    public string DeviceName =>
        Update.MatchedDriver?.DeviceName ?? Update.FixesProblemDevice?.Name ?? Update.DriverModel ?? "(não identificado)";
    public bool FixesProblem => Update.FixesProblemDevice is not null;
    public string? FixesProblemText => Update.FixesProblemDevice is { } p ? $"Corrige: {p.ErrorDescription}" : null;
    public string? CurrentVersion => Update.MatchedDriver?.DriverVersion;
    public DateTime? CurrentDate => Update.MatchedDriver?.DriverDate;
    public DateTime? NewDate => Update.DriverDate;
    public string Size => Update.DownloadSizeText;
}
