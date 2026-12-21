using System.Management;

namespace DriverUpdater.Core.Services;

/// <summary>Cria pontos de restauração do sistema via WMI (root\default:SystemRestore).</summary>
public sealed class RestorePointService
{
    private const uint DeviceDriverInstall = 10;   // RestorePointType
    private const uint BeginSystemChange = 100;    // EventType

    /// <summary>
    /// Cria um ponto de restauração. Retorna true se deu certo.
    /// Atenção: por padrão o Windows só permite um ponto a cada 24 h; nesse caso ele
    /// retorna sucesso sem criar um novo. A Proteção do Sistema precisa estar ativada no C:.
    /// </summary>
    public Task<(bool Success, string Message)> CreateAsync(string description, CancellationToken ct = default) =>
        Task.Run(() =>
        {
            try
            {
                var scope = new ManagementScope(@"\\.\root\default");
                using var cls = new ManagementClass(scope, new ManagementPath("SystemRestore"), null);
                using var inParams = cls.GetMethodParameters("CreateRestorePoint");
                inParams["Description"] = description;
                inParams["RestorePointType"] = DeviceDriverInstall;
                inParams["EventType"] = BeginSystemChange;

                using var outParams = cls.InvokeMethod("CreateRestorePoint", inParams, null);
                var rv = Convert.ToUInt32(outParams["ReturnValue"]);
                return rv == 0
                    ? (true, "Ponto de restauração criado (ou já existe um recente).")
                    : (false, $"CreateRestorePoint retornou {rv}. A Proteção do Sistema está ativada?");
            }
            catch (Exception ex)
            {
                return (false, $"Não foi possível criar o ponto de restauração: {ex.Message}");
            }
        }, ct);
}
