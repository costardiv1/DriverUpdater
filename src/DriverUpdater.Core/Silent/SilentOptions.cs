namespace DriverUpdater.Core.Silent;

/// <summary>Opções da linha de comando do modo silencioso.</summary>
public sealed record SilentOptions
{
    public const int MaxRounds = 3;

    public const string Usage =
        """
        DriverUpdater.exe /silent [/restart] [/nobackup] [/log arquivo]

        /silent    Procura e instala todos os drivers sem abrir janela
        /restart   Reinicia se algum driver pedir e continua depois (até 3 rodadas)
        /nobackup  Não cria ponto de restauração nem backup
        /log       Arquivo de registro (padrão: C:\ProgramData\DriverUpdater\silent.log)

        Código de saída: 0 = sucesso, 3010 = precisa reiniciar (ou já está reiniciando),
        1 = falha, 2 = opção inválida.
        """;

    public bool Restart { get; init; }
    public bool NoBackup { get; init; }
    public string LogPath { get; init; } = DefaultLogPath;

    /// <summary>Rodada atual. Passada pelo próprio programa ao continuar depois de reiniciar.</summary>
    public int Round { get; init; } = 1;

    public static string DefaultLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DriverUpdater", "silent.log");

    /// <summary>Lê os argumentos. Aceita /opção, -opção e --opção, sem diferenciar maiúsculas.</summary>
    public static bool TryParse(IReadOnlyList<string> args, out SilentOptions options, out string? error)
    {
        options = new SilentOptions();
        error = null;
        bool silent = false;

        for (int i = 0; i < args.Count && error is null; i++)
        {
            switch (Name(args[i]))
            {
                case "silent": silent = true; break;
                case "restart": options = options with { Restart = true }; break;
                case "nobackup": options = options with { NoBackup = true }; break;
                case "log" when i + 1 < args.Count && args[i + 1].Trim().Length > 0:
                    options = options with { LogPath = Path.GetFullPath(args[++i]) };
                    break;
                case "log": error = "/log precisa do caminho de um arquivo."; break;
                case "round" when i + 1 < args.Count && int.TryParse(args[i + 1], out int n) && n is >= 1 and <= MaxRounds:
                    options = options with { Round = n };
                    i++;
                    break;
                default: error = $"Opção inválida: {args[i]}"; break;
            }
        }

        if (error is null && !silent) error = "Falta a opção /silent.";
        return error is null;
    }

    private static string? Name(string arg) =>
        arg.StartsWith('/') || arg.StartsWith('-') ? arg.TrimStart('/', '-').ToLowerInvariant() : null;

    /// <summary>Argumentos para continuar na próxima rodada.</summary>
    public string ArgumentsForNextRound() =>
        $"/silent /restart{(NoBackup ? " /nobackup" : "")} /log \"{LogPath}\" /round {Round + 1}";
}
