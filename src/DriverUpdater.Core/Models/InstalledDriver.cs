namespace DriverUpdater.Core.Models;

/// <summary>Um driver instalado no sistema, lido do WMI (Win32_PnPSignedDriver).</summary>
public sealed record InstalledDriver
{
    public required string DeviceName { get; init; }
    public string? DeviceClass { get; init; }
    public string? Manufacturer { get; init; }
    public string? DriverProvider { get; init; }
    public string? DriverVersion { get; init; }
    public DateTime? DriverDate { get; init; }
    public string? InfName { get; init; }
    public string? HardwareId { get; init; }
    public string? DeviceId { get; init; }
    public bool IsSigned { get; init; }

    /// <summary>
    /// Os drivers que já vêm no Windows usam sempre a data 21/06/2006, de propósito, para que qualquer
    /// driver do fabricante tenha prioridade. Essa data não indica a idade real.
    /// </summary>
    public bool HasPlaceholderDate => DriverDate is { } d && d.Date >= new DateTime(2006, 6, 20) && d.Date <= new DateTime(2006, 6, 21);

    /// <summary>Idade do driver em anos (aproximada), útil para destacar drivers antigos.</summary>
    public double? AgeInYears => DriverDate is { } d && !HasPlaceholderDate ? (DateTime.Now - d).TotalDays / 365.25 : null;
}
