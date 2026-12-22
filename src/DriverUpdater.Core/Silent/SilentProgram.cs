namespace DriverUpdater.Core.Silent;

/// <summary>Entrada do modo silencioso: argumentos, registro em arquivo e código de saída. Nunca mostra janela.</summary>
public static class SilentProgram
{
    public static int Run(string[] args)
    {
        bool valid = SilentOptions.TryParse(args, out var options, out var error);
        using var writer = OpenLog(options.LogPath);
        var gate = new object();
        void Log(string message)
        {
            lock (gate) writer.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}");
        }

        if (!valid)
        {
            Log(error!);
            return SilentRunner.InvalidArguments;
        }

        using var mutex = new Mutex(false, @"Global\DriverUpdaterSilent");
        bool owned;
        try { owned = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { owned = true; }
        if (!owned)
        {
            Log("O modo silencioso já está rodando.");
            return SilentRunner.Failure;
        }

        try
        {
            int code = Task.Run(() => new SilentRunner(new WindowsSilentSystem(), options, Log).RunAsync()).GetAwaiter().GetResult();
            Log($"Fim. Código de saída: {code}");
            return code;
        }
        catch (Exception ex)
        {
            Log($"Erro inesperado: {ex}");
            return SilentRunner.Failure;
        }
        finally { mutex.ReleaseMutex(); }
    }

    private static TextWriter OpenLog(string path)
    {
        foreach (var candidate in new[] { path, SilentOptions.DefaultLogPath })
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(candidate)!);
                return new StreamWriter(new FileStream(candidate, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return TextWriter.Null; // sem registro, mas os drivers ainda são instalados
    }
}
