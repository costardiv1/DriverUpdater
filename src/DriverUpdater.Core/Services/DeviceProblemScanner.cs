using System.Management;
using DriverUpdater.Core.Models;

namespace DriverUpdater.Core.Services;

/// <summary>Lista os dispositivos com problema ou sem driver (Win32_PnPEntity com ConfigManagerErrorCode diferente de 0).</summary>
public sealed class DeviceProblemScanner
{
    private const string Query =
        "SELECT Name, PNPClass, Manufacturer, DeviceID, HardwareID, CompatibleID, ConfigManagerErrorCode " +
        "FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0";

    public Task<IReadOnlyList<ProblemDevice>> ScanAsync(CancellationToken ct = default) =>
        Task.Run<IReadOnlyList<ProblemDevice>>(() =>
        {
            var list = new List<ProblemDevice>();
            using var searcher = new ManagementObjectSearcher(Query);
            using var results = searcher.Get();

            foreach (ManagementObject mo in results)
            {
                ct.ThrowIfCancellationRequested();
                using (mo)
                {
                    var hwIds = mo["HardwareID"] as string[] ?? [];
                    var deviceId = mo["DeviceID"] as string;
                    list.Add(new ProblemDevice
                    {
                        // Dispositivos sem driver muitas vezes não têm nome: usamos o ID para não mostrar linha vazia.
                        Name = mo["Name"] as string is { Length: > 0 } n ? n : $"Dispositivo desconhecido ({hwIds.FirstOrDefault() ?? deviceId})",
                        DeviceClass = mo["PNPClass"] as string,
                        Manufacturer = mo["Manufacturer"] as string,
                        DeviceId = deviceId,
                        HardwareIds = hwIds,
                        CompatibleIds = mo["CompatibleID"] as string[] ?? [],
                        ErrorCode = Convert.ToUInt32(mo["ConfigManagerErrorCode"] ?? 0u),
                    });
                }
            }

            // Primeiro os que um driver pode resolver; os desativados vão para o fim.
            return list
                .OrderByDescending(d => d.IsDriverProblem)
                .ThenBy(d => d.IsDisabled)
                .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, ct);
}
