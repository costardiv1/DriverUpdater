using System.Management;
using DriverUpdater.Core.Models;

namespace DriverUpdater.Core.Services;

/// <summary>Lista os drivers instalados usando WMI (Win32_PnPSignedDriver).</summary>
public sealed class DriverScanner
{
    private const string Query =
        "SELECT DeviceName, DeviceClass, Manufacturer, DriverProviderName, DriverVersion, " +
        "DriverDate, InfName, HardWareID, DeviceID, IsSigned FROM Win32_PnPSignedDriver";

    public Task<IReadOnlyList<InstalledDriver>> ScanAsync(CancellationToken ct = default) =>
        Task.Run<IReadOnlyList<InstalledDriver>>(() =>
        {
            var list = new List<InstalledDriver>();
            using var searcher = new ManagementObjectSearcher(Query);
            using var results = searcher.Get();

            foreach (ManagementObject mo in results)
            {
                ct.ThrowIfCancellationRequested();
                using (mo)
                {
                    var name = mo["DeviceName"] as string;
                    // Entradas sem nome geralmente são componentes internos sem interesse para o usuário.
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    list.Add(new InstalledDriver
                    {
                        DeviceName = name,
                        DeviceClass = mo["DeviceClass"] as string,
                        Manufacturer = mo["Manufacturer"] as string,
                        DriverProvider = mo["DriverProviderName"] as string,
                        DriverVersion = mo["DriverVersion"] as string,
                        DriverDate = ParseCimDate(mo["DriverDate"] as string),
                        InfName = mo["InfName"] as string,
                        HardwareId = mo["HardWareID"] as string,
                        DeviceId = mo["DeviceID"] as string,
                        IsSigned = mo["IsSigned"] is true,
                    });
                }
            }

            return list
                .OrderBy(d => d.DeviceClass, StringComparer.OrdinalIgnoreCase)
                .ThenBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, ct);

    private static DateTime? ParseCimDate(string? cim)
    {
        if (string.IsNullOrWhiteSpace(cim)) return null;
        try { return ManagementDateTimeConverter.ToDateTime(cim); }
        catch { return null; }
    }
}
