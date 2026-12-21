using System.Runtime.InteropServices;
using DriverUpdater.Core.Services;
using Xunit;

namespace DriverUpdater.Tests;

/// <summary>
/// Confere, no Windows, que o Windows Update aceita nossos callbacks. Com uma lista vazia nada é baixado nem instalado:
/// a resposta esperada é "nenhuma atualização" (WU_E_NO_UPDATE), e não um erro de tipo ou de argumento.
/// </summary>
public class WindowsUpdateAgentTests
{
    private const int NoUpdate = unchecked((int)0x80240024);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Begin_calls_accept_our_callbacks(bool download)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;

        dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
        dynamic empty = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
        object target = download ? session.CreateUpdateDownloader() : session.CreateUpdateInstaller();
        ((dynamic)target).Updates = empty;

        var ex = Assert.ThrowsAny<Exception>(() =>
            download ? WindowsUpdateService.BeginDownload(target) : WindowsUpdateService.BeginInstall(target));
        Assert.True(ex.HResult == NoUpdate, $"0x{ex.HResult:X8} {ex}");
    }
}
