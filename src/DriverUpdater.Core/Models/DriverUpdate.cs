namespace DriverUpdater.Core.Models;

/// <summary>Uma atualização de driver oferecida pelo Windows Update.</summary>
public sealed class DriverUpdate
{
    public required string UpdateId { get; init; }
    public required string Title { get; init; }
    public string? DriverModel { get; init; }
    public string? DriverManufacturer { get; init; }
    public string? DriverClass { get; init; }
    public string? DriverHardwareId { get; init; }
    public DateTime? DriverDate { get; init; }
    public long DownloadSizeBytes { get; init; }

    /// <summary>Driver instalado correspondente, quando conseguimos identificar.</summary>
    public InstalledDriver? MatchedDriver { get; set; }

    /// <summary>Dispositivo com problema (por exemplo, sem driver) que esta atualização deve resolver.</summary>
    public ProblemDevice? FixesProblemDevice { get; set; }

    public string DownloadSizeText => DownloadSizeBytes switch
    {
        <= 0 => "?",
        < 1024 * 1024 => $"{DownloadSizeBytes / 1024.0:0} KB",
        _ => $"{DownloadSizeBytes / 1024.0 / 1024.0:0.0} MB",
    };
}
