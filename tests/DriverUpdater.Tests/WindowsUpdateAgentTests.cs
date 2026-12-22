using System.Reflection;
using System.Runtime.InteropServices;
using DriverUpdater.Core.Services;
using Xunit;

namespace DriverUpdater.Tests;

/// <summary>
/// Confere, no Windows, que o Windows Update aceita nossos callbacks. Com uma lista vazia nada é baixado nem instalado:
/// a chamada assíncrona deve dar a mesma resposta da síncrona, e não um erro de tipo ou de argumento só dela.
/// </summary>
public class WindowsUpdateAgentTests
{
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

        string begin = download ? "BeginDownload" : "BeginInstall";
        int sync = Code(() => Call(target, download ? "Download" : "Install"));
        int ours = Code(() => download ? WindowsUpdateService.BeginDownload(target) : WindowsUpdateService.BeginInstall(target));
        int wrongType = Code(() => Call(target, begin, "x", "x", "x"));
        int plain = Code(() => Call(target, begin, new WuaCallbacks(), new WuaCallbacks(), "x"));
        int nullCallbacks = Code(() => Call(target, begin, new UnknownWrapper(null), new UnknownWrapper(null), "x"));

        Assert.True(ours == sync,
            $"sync=0x{sync:X8} ours=0x{ours:X8} plain=0x{plain:X8} null=0x{nullCallbacks:X8} wrongType=0x{wrongType:X8}");
    }

    /// <summary>
    /// Fica nesta classe para não rodar em paralelo com o teste acima, que usa os mesmos objetos COM.
    /// Repete, em sequência e ao mesmo tempo, porque uma operação não pode pegar objetos que a anterior está liberando.
    /// </summary>
    [Fact]
    public async Task Windows_reports_installer_state_repeatedly()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
        var service = new WindowsUpdateService();
        for (int i = 0; i < 50; i++) Assert.True(Enum.IsDefined(await service.GetInstallerStateAsync()));
        foreach (var state in await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => service.GetInstallerStateAsync())))
            Assert.True(Enum.IsDefined(state));
    }

    private static object? Call(object target, string method, params object[] args) =>
        target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, args);

    private static int Code(Func<object?> call)
    {
        try { call(); return 0; }
        catch (TargetInvocationException ex) { return ex.InnerException!.HResult; }
        catch (Exception ex) { return ex.HResult; }
    }
}
