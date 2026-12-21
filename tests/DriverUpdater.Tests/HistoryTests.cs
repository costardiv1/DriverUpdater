using DriverUpdater.Core.Models;
using DriverUpdater.Core.Services;
using Xunit;

namespace DriverUpdater.Tests;

public class HistoryTests
{
    [Fact]
    public async Task Appends_and_reloads_entries()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var svc = new HistoryService(path);
            await svc.AppendAsync([new HistoryEntry { Title = "A", Outcome = InstallOutcome.Succeeded }]);
            await svc.AppendAsync([new HistoryEntry { Title = "B", Outcome = InstallOutcome.Failed, Error = "x" }]);

            var all = await svc.LoadAsync();
            Assert.Equal(["A", "B"], all.Select(e => e.Title));
            Assert.Equal(InstallOutcome.Failed, all[1].Outcome);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Corrupted_file_returns_empty_list()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        await File.WriteAllTextAsync(path, "{ isso não é json");
        try { Assert.Empty(await new HistoryService(path).LoadAsync()); }
        finally { File.Delete(path); }
    }
}
