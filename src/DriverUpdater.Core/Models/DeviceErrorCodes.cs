namespace DriverUpdater.Core.Models;

/// <summary>
/// Códigos de erro do Gerenciador de Dispositivos (ConfigManagerErrorCode).
/// Referência: https://learn.microsoft.com/windows-hardware/drivers/install/device-manager-error-messages
/// </summary>
public static class DeviceErrorCodes
{
    private static readonly Dictionary<uint, string> Descriptions = new()
    {
        [1] = "Dispositivo não configurado corretamente",
        [3] = "O driver pode estar corrompido ou faltar memória",
        [10] = "O dispositivo não pode ser iniciado",
        [12] = "Não há recursos livres suficientes para o dispositivo",
        [14] = "É preciso reiniciar o computador",
        [16] = "O Windows não identificou todos os recursos usados",
        [18] = "É preciso reinstalar os drivers deste dispositivo",
        [19] = "Informação de configuração do Registro incompleta ou danificada",
        [21] = "O Windows está removendo este dispositivo",
        [22] = "Dispositivo desativado",
        [24] = "Dispositivo ausente, com defeito ou sem todos os drivers",
        [28] = "Os drivers deste dispositivo não estão instalados",
        [29] = "Dispositivo desativado pelo firmware",
        [31] = "O Windows não conseguiu carregar os drivers necessários",
        [32] = "O serviço do driver está desativado",
        [33] = "Não foi possível determinar os recursos necessários",
        [34] = "O dispositivo precisa ser configurado manualmente",
        [35] = "O firmware (BIOS/UEFI) não tem informação suficiente para o dispositivo",
        [37] = "Falha ao inicializar o driver",
        [38] = "Uma instância anterior do driver ainda está na memória",
        [39] = "Driver corrompido ou ausente",
        [40] = "Informação do serviço do driver ausente ou incorreta no Registro",
        [41] = "Driver carregado, mas o dispositivo não foi encontrado",
        [43] = "O dispositivo relatou problemas e foi parado",
        [45] = "Dispositivo não está conectado",
        [47] = "Dispositivo preparado para remoção segura",
        [48] = "Driver bloqueado por problemas de compatibilidade",
        [49] = "O Registro do sistema excedeu o limite de tamanho",
        [52] = "Assinatura digital do driver não pôde ser verificada",
    };

    /// <summary>Códigos em que instalar ou reinstalar um driver costuma resolver.</summary>
    private static readonly HashSet<uint> DriverRelated = [1, 3, 10, 18, 24, 28, 31, 32, 37, 39, 40, 41, 43, 48, 52];

    public static string Describe(uint code) =>
        Descriptions.TryGetValue(code, out var d) ? d : $"Problema desconhecido (código {code})";

    public static bool IsDriverRelated(uint code) => DriverRelated.Contains(code);
}
