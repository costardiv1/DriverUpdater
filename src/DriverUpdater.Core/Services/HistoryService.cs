using System.Text.Json;
using System.Text.Json.Serialization;
using DriverUpdater.Core.Models;

namespace DriverUpdater.Core.Services;

/// <summary>Guarda o histórico de instalações num JSON em %LocalAppData%\DriverUpdater.</summary>
public sealed class HistoryService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public HistoryService(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriverUpdater", "history.json");
    }

    public async Task<List<HistoryEntry>> LoadAsync()
    {
        if (!File.Exists(_path)) return [];
        try
        {
            await using var fs = File.OpenRead(_path);
            return await JsonSerializer.DeserializeAsync<List<HistoryEntry>>(fs, Options) ?? [];
        }
        catch (JsonException)
        {
            return []; // arquivo corrompido: começa do zero em vez de travar o programa
        }
    }

    public async Task AppendAsync(IEnumerable<HistoryEntry> entries)
    {
        var all = await LoadAsync();
        all.AddRange(entries);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        await using (var fs = File.Create(tmp))
            await JsonSerializer.SerializeAsync(fs, all, Options);
        File.Move(tmp, _path, overwrite: true);
    }
}
