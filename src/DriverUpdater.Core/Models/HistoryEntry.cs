namespace DriverUpdater.Core.Models;

public enum InstallOutcome { Succeeded, SucceededWithErrors, Failed, Aborted, Unknown }

/// <summary>Registro de uma instalação feita pelo programa.</summary>
public sealed record HistoryEntry
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public required string Title { get; init; }
    public string? DeviceName { get; init; }
    public string? PreviousVersion { get; init; }
    public InstallOutcome Outcome { get; init; }
    public bool RebootRequired { get; init; }
    public string? BackupFolder { get; init; }
    public string? Error { get; init; }
}
