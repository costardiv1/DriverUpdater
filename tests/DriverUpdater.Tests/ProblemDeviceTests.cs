using DriverUpdater.Core.Models;
using DriverUpdater.Core.Services;
using Xunit;

namespace DriverUpdater.Tests;

public class ProblemDeviceTests
{
    private static ProblemDevice Device(uint code, params string[] hwIds) => new()
    {
        Name = "Dispositivo desconhecido",
        ErrorCode = code,
        HardwareIds = hwIds,
        CompatibleIds = [@"PCI\CC_0280"],
    };

    private static DriverUpdate Update(string hwId) => new() { UpdateId = "1", Title = "x", DriverHardwareId = hwId };

    [Fact]
    public void Update_matches_missing_driver_device_by_any_hardware_id()
    {
        var dev = Device(28, @"PCI\VEN_8086&DEV_A0F0&SUBSYS_00748086&REV_20", @"PCI\VEN_8086&DEV_A0F0&SUBSYS_00748086");
        Assert.Same(dev, WindowsUpdateService.FindProblemMatch(Update(@"PCI\VEN_8086&DEV_A0F0&SUBSYS_00748086"), [dev]));
    }

    [Fact]
    public void Update_matches_by_compatible_id()
    {
        var dev = Device(28, @"PCI\VEN_1234&DEV_5678");
        Assert.Same(dev, WindowsUpdateService.FindProblemMatch(Update(@"PCI\CC_0280"), [dev]));
    }

    [Fact]
    public void Generic_vendor_id_does_not_match_every_driver_from_that_vendor()
    {
        var dev = Device(28, @"PCI\VEN_8086&DEV_8C3A&SUBSYS_1") with { CompatibleIds = [@"PCI\VEN_8086&DEV_8C3A", @"PCI\VEN_8086"] };
        Assert.Null(WindowsUpdateService.FindProblemMatch(Update(@"PCI\VEN_8086&DEV_0412"), [dev]));
        Assert.Same(dev, WindowsUpdateService.FindProblemMatch(Update(@"PCI\VEN_8086&DEV_8C3A"), [dev]));
        Assert.False(WindowsUpdateService.HardwareIdMatches(@"PCI\VEN_8086", @"PCI\VEN_8086&DEV_0412"));
    }

    [Fact]
    public void Disabled_devices_are_never_matched()
    {
        var dev = Device(22, @"PCI\VEN_8086&DEV_A0F0");
        Assert.Null(WindowsUpdateService.FindProblemMatch(Update(@"PCI\VEN_8086&DEV_A0F0"), [dev]));
    }

    [Theory]
    [InlineData(@"PCI\VEN_8086&DEV_A0F0&SUBSYS_1", @"PCI\VEN_8086&DEV_A0F0", true)]
    [InlineData(@"pci\ven_8086&dev_a0f0", @"PCI\VEN_8086&DEV_A0F0", true)]
    [InlineData(@"PCI\VEN_8086&DEV_A0F0", @"PCI\VEN_8086&DEV_A0F", false)]  // prefixo no meio do código não vale
    [InlineData(@"USB\VID_046D&PID_C52B", @"USB\VID_046D&PID_C52C", false)]
    [InlineData(null, @"PCI\VEN_8086", false)]
    public void Hardware_id_matching_respects_separators(string? device, string update, bool expected) =>
        Assert.Equal(expected, WindowsUpdateService.HardwareIdMatches(device, update));

    [Theory]
    [InlineData(28u, true, false)]
    [InlineData(43u, true, false)]
    [InlineData(22u, false, true)]
    [InlineData(45u, false, false)]
    public void Classifies_error_codes(uint code, bool driverProblem, bool disabled)
    {
        var dev = Device(code);
        Assert.Equal(driverProblem, dev.IsDriverProblem);
        Assert.Equal(disabled, dev.IsDisabled);
    }

    [Fact]
    public void Describes_known_and_unknown_codes()
    {
        Assert.Equal("Os drivers deste dispositivo não estão instalados", DeviceErrorCodes.Describe(28));
        Assert.Contains("999", DeviceErrorCodes.Describe(999));
    }

    [Fact]
    public void Primary_hardware_id_falls_back_to_device_id()
    {
        var dev = new ProblemDevice { Name = "x", DeviceId = @"ROOT\UNKNOWN\0000" };
        Assert.Equal(@"ROOT\UNKNOWN\0000", dev.PrimaryHardwareId);
    }
}
