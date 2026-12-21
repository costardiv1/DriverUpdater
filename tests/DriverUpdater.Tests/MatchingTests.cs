using DriverUpdater.Core.Models;
using DriverUpdater.Core.Services;
using Xunit;

namespace DriverUpdater.Tests;

public class MatchingTests
{
    private static readonly InstalledDriver[] Installed =
    [
        new() { DeviceName = "Intel(R) Wi-Fi 6 AX201 160MHz", HardwareId = @"PCI\VEN_8086&DEV_A0F0&SUBSYS_00748086", DriverVersion = "22.150.0.3" },
        new() { DeviceName = "Realtek High Definition Audio", HardwareId = @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0256" },
    ];

    [Fact]
    public void Matches_by_exact_hardware_id_ignoring_case()
    {
        var u = new DriverUpdate { UpdateId = "1", Title = "Intel - Net", DriverHardwareId = @"pci\ven_8086&dev_a0f0&subsys_00748086" };
        Assert.Equal("22.150.0.3", WindowsUpdateService.FindMatch(u, Installed)?.DriverVersion);
    }

    [Fact]
    public void Matches_when_update_id_is_less_specific_prefix()
    {
        var u = new DriverUpdate { UpdateId = "2", Title = "Realtek - Audio", DriverHardwareId = @"HDAUDIO\FUNC_01&VEN_10EC" };
        Assert.Equal("Realtek High Definition Audio", WindowsUpdateService.FindMatch(u, Installed)?.DeviceName);
    }

    [Fact]
    public void Falls_back_to_model_name()
    {
        var u = new DriverUpdate { UpdateId = "3", Title = "x", DriverHardwareId = @"USB\VID_FFFF", DriverModel = "Realtek High Definition Audio" };
        Assert.NotNull(WindowsUpdateService.FindMatch(u, Installed));
    }

    [Fact]
    public void Returns_null_when_nothing_matches()
    {
        var u = new DriverUpdate { UpdateId = "4", Title = "x", DriverHardwareId = @"USB\VID_FFFF", DriverModel = "Outro" };
        Assert.Null(WindowsUpdateService.FindMatch(u, Installed));
    }

    [Theory]
    [InlineData(0, "?")]
    [InlineData(512 * 1024, "512 KB")]
    [InlineData(5 * 1024 * 1024 + 512 * 1024, "5.5 MB")]
    public void Formats_download_size(long bytes, string expected)
    {
        var text = new DriverUpdate { UpdateId = "x", Title = "x", DownloadSizeBytes = bytes }.DownloadSizeText;
        Assert.Equal(expected, text.Replace(',', '.'));
    }
}
