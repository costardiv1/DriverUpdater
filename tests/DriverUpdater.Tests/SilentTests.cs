using System.Runtime.InteropServices;
using System.Xml.Linq;
using DriverUpdater.Core.Models;
using DriverUpdater.Core.Services;
using DriverUpdater.Core.Silent;
using Xunit;

namespace DriverUpdater.Tests;

public class SilentTests
{
    private sealed class FakeSystem : ISilentSystem
    {
        public Queue<Func<string[]>> Searches { get; } = new();
        public Queue<InstallerState> States { get; } = new();
        public HashSet<string> Failing { get; } = [];
        public HashSet<string> NeedRestart { get; } = [];
        public List<string> Calls { get; } = [];

        public FakeSystem Finds(params string[] ids) { Searches.Enqueue(() => ids); return this; }

        public Task<IReadOnlyList<DriverUpdate>> SearchAsync()
        {
            Calls.Add("search");
            var ids = Searches.Count > 0 ? Searches.Dequeue()() : [];
            return Task.FromResult<IReadOnlyList<DriverUpdate>>(ids.Select(id => new DriverUpdate { UpdateId = id, Title = id }).ToList());
        }
        public Task<IReadOnlyList<InstallResult>> InstallAsync(IReadOnlyList<DriverUpdate> updates, IProgress<InstallProgress> progress)
        {
            Calls.Add("install " + string.Join(",", updates.Select(u => u.UpdateId)));
            return Task.FromResult<IReadOnlyList<InstallResult>>(updates.Select(u => new InstallResult(u,
                Failing.Contains(u.UpdateId) ? InstallOutcome.Failed : InstallOutcome.Succeeded, NeedRestart.Contains(u.UpdateId))).ToList());
        }
        public Task<InstallerState> GetInstallerStateAsync() => Task.FromResult(States.Count > 0 ? States.Dequeue() : InstallerState.Ready);
        public Task<(bool, string)> CreateRestorePointAsync() { Calls.Add("restorepoint"); return Task.FromResult((true, "ok")); }
        public Task<string> BackupAsync() { Calls.Add("backup"); return Task.FromResult("x"); }
        public Task ScheduleResumeAsync(string arguments) { Calls.Add("resume " + arguments); return Task.CompletedTask; }
        public Task CancelResumeAsync() { Calls.Add("cancel"); return Task.CompletedTask; }
        public Task RestartAsync() { Calls.Add("restart"); return Task.CompletedTask; }
        public Task DelayAsync(TimeSpan time) { Calls.Add("delay"); return Task.CompletedTask; }
    }

    private static SilentOptions Parse(params string[] args)
    {
        Assert.True(SilentOptions.TryParse(args, out var o, out var error), error);
        return o;
    }

    private static Task<int> Run(FakeSystem s, params string[] extra) =>
        new SilentRunner(s, Parse(["/silent", .. extra]), _ => { }).RunAsync();

    [Fact]
    public async Task Nothing_to_install_is_success()
    {
        var s = new FakeSystem();
        Assert.Equal(0, await Run(s));
        Assert.Equal(["cancel", "search"], s.Calls);
    }

    [Fact]
    public async Task Searches_again_after_installing_and_skips_what_was_installed()
    {
        var s = new FakeSystem().Finds("a").Finds("a", "b").Finds("a", "b");
        Assert.Equal(0, await Run(s));
        Assert.Equal(["cancel", "search", "restorepoint", "backup", "install a", "search", "install b", "search"], s.Calls);
    }

    [Fact]
    public async Task Restart_schedules_next_round_before_restarting()
    {
        var s = new FakeSystem().Finds("a");
        s.NeedRestart.Add("a");
        Assert.Equal(3010, await Run(s, "/restart", "/nobackup", "/log", "/tmp/d.log"));
        Assert.Equal("install a", s.Calls[^3]);
        Assert.StartsWith("resume /silent /restart /nobackup /log \"", s.Calls[^2]);
        Assert.EndsWith("/round 2", s.Calls[^2]);
        Assert.Equal("restart", s.Calls[^1]);
    }

    [Fact]
    public async Task Last_round_restarts_without_scheduling_another()
    {
        var s = new FakeSystem().Finds("a");
        s.NeedRestart.Add("a");
        Assert.Equal(3010, await Run(s, "/restart", "/round", "3"));
        Assert.Equal(["cancel", "search", "install a", "restart"], s.Calls);
    }

    [Fact]
    public async Task Without_restart_option_never_restarts()
    {
        var s = new FakeSystem().Finds("a");
        s.NeedRestart.Add("a");
        Assert.Equal(3010, await Run(s, "/nobackup"));
        Assert.Equal("install a", s.Calls[^1]);
    }

    [Fact]
    public async Task Never_installs_more_than_three_rounds()
    {
        var s = new FakeSystem().Finds("a").Finds("b").Finds("c").Finds("d");
        Assert.Equal(0, await Run(s, "/nobackup"));
        Assert.Equal(3, s.Calls.Count(c => c.StartsWith("install")));
    }

    [Fact]
    public async Task Failure_is_reported_and_stops()
    {
        var s = new FakeSystem().Finds("a");
        s.Failing.Add("a");
        Assert.Equal(1, await Run(s, "/nobackup"));
        Assert.Single(s.Calls, c => c.StartsWith("install"));
    }

    [Fact]
    public async Task Search_retries_while_network_comes_up_then_gives_up()
    {
        var s = new FakeSystem();
        s.Searches.Enqueue(() => throw new COMException("sem rede"));
        Assert.Equal(0, await Run(s));
        Assert.Equal(["cancel", "search", "delay", "search"], s.Calls);

        var offline = new FakeSystem();
        for (int i = 0; i < 20; i++) offline.Searches.Enqueue(() => throw new COMException("sem rede"));
        Assert.Equal(1, await Run(offline));
        Assert.Equal(10, offline.Calls.Count(c => c == "search"));
    }

    [Fact]
    public async Task Waits_for_windows_update_and_honours_pending_restart()
    {
        var busy = new FakeSystem().Finds("a");
        busy.States.Enqueue(InstallerState.Busy);
        Assert.Equal(0, await Run(busy, "/nobackup"));
        Assert.Equal(["cancel", "search", "delay", "install a", "search"], busy.Calls);

        var pending = new FakeSystem().Finds("a");
        pending.States.Enqueue(InstallerState.RestartFirst);
        Assert.Equal(3010, await Run(pending, "/restart"));
        Assert.DoesNotContain(pending.Calls, c => c.StartsWith("install"));
        Assert.Equal("restart", pending.Calls[^1]);
    }

    [Theory]
    [InlineData("/silent", "/bogus")]
    [InlineData("/restart")]
    [InlineData("/silent", "/log")]
    [InlineData("/silent", "/round", "9")]
    [InlineData("silent")]
    public void Rejects_bad_arguments(params string[] args) => Assert.False(SilentOptions.TryParse(args, out _, out _));

    [Fact]
    public void Accepts_dashes_and_any_case() => Assert.True(Parse("-Silent", "--RESTART") is { Restart: true, NoBackup: false, Round: 1 });

    [Fact]
    public void Task_xml_escapes_paths()
    {
        var xml = XDocument.Parse(ResumeTask.BuildXml(@"C:\a & b\DriverUpdater.exe", "/log \"C:\\x y.log\""));
        Assert.Contains(xml.Descendants(), e => e.Name.LocalName == "Command" && e.Value == @"C:\a & b\DriverUpdater.exe");
        Assert.Contains(xml.Descendants(), e => e.Name.LocalName == "Arguments" && e.Value == "/log \"C:\\x y.log\"");
    }

    /// <summary>No Windows, cria e apaga a tarefa de verdade (com outro nome, e ela só rodaria ao ligar o PC).</summary>
    [Fact]
    public async Task Windows_accepts_the_resume_task()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || !AdminHelper.IsRunningAsAdmin()) return;
        var task = new ResumeTask("DriverUpdater - teste " + Guid.NewGuid());
        await task.CreateAsync(@"C:\Windows\System32\whoami.exe", "/silent /log \"C:\\x y.log\"");
        Assert.True(await task.ExistsAsync());
        await task.DeleteAsync();
        Assert.False(await task.ExistsAsync());
    }

    [Fact]
    public async Task Windows_reports_installer_state()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
        Assert.True(Enum.IsDefined(await new WindowsUpdateService().GetInstallerStateAsync()));
    }
}
