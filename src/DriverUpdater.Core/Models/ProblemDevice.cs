namespace DriverUpdater.Core.Models;

/// <summary>Um dispositivo que o Windows indica com problema (o ponto de exclamação no Gerenciador de Dispositivos).</summary>
public sealed record ProblemDevice
{
    public required string Name { get; init; }
    public string? DeviceClass { get; init; }
    public string? Manufacturer { get; init; }
    public string? DeviceId { get; init; }
    public IReadOnlyList<string> HardwareIds { get; init; } = [];
    public IReadOnlyList<string> CompatibleIds { get; init; } = [];
    public uint ErrorCode { get; init; }

    public string ErrorDescription => DeviceErrorCodes.Describe(ErrorCode);

    /// <summary>Problemas que um driver novo pode resolver (sem driver, driver corrompido, etc.).</summary>
    public bool IsDriverProblem => DeviceErrorCodes.IsDriverRelated(ErrorCode);

    /// <summary>Dispositivo desativado pelo usuário (código 22), que não é defeito.</summary>
    public bool IsDisabled => ErrorCode == 22;

    /// <summary>O ID mais específico, que é o melhor para pesquisar no site do fabricante.</summary>
    public string? PrimaryHardwareId => HardwareIds.FirstOrDefault() ?? DeviceId;
}
