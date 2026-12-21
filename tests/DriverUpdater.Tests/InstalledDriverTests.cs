using DriverUpdater.Core.Models;
using Xunit;

namespace DriverUpdater.Tests;

public class InstalledDriverTests
{
    [Fact]
    public void Windows_builtin_placeholder_date_has_no_age() =>
        Assert.Null(new InstalledDriver { DeviceName = "Teclado HID", DriverDate = new DateTime(2006, 6, 21) }.AgeInYears);

    [Fact]
    public void Old_vendor_driver_has_age() =>
        Assert.True(new InstalledDriver { DeviceName = "x", DriverDate = DateTime.Now.AddYears(-5) }.AgeInYears > 4.9);
}
