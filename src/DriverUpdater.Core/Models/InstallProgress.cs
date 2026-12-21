namespace DriverUpdater.Core.Models;

public enum InstallStage { Waiting, Locating, Downloading, Installing, Finished }

/// <summary>Andamento de uma atualização. Percent e bytes vêm do Windows Update; Percent é null quando ele não informa.</summary>
public sealed record InstallProgress(DriverUpdate Update, InstallStage Stage)
{
    public int? Percent { get; init; }
    public long BytesDone { get; init; }
    public long BytesTotal { get; init; }
    public InstallResult? Result { get; init; }
}
