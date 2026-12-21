using System.Runtime.InteropServices;

namespace DriverUpdater.Core.Services;

// O WUA exige objetos de callback nas chamadas assíncronas (BeginDownload/BeginInstall).
// Eles ficam vazios: o andamento é lido por consulta (GetProgress), na nossa própria thread.

[ComImport, Guid("8C3F1CDD-6173-4591-AEBD-A56A53CA77C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDownloadProgressChangedCallback { void Invoke(IntPtr job, IntPtr args); }

[ComImport, Guid("77254866-9F5B-4C8E-B9E2-C77A8530D64B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDownloadCompletedCallback { void Invoke(IntPtr job, IntPtr args); }

[ComImport, Guid("E01402D5-F8DA-43BA-A012-38894BD048F1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IInstallationProgressChangedCallback { void Invoke(IntPtr job, IntPtr args); }

[ComImport, Guid("45F4F6F3-D602-4F98-9A8A-3EFA152AD2D3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IInstallationCompletedCallback { void Invoke(IntPtr job, IntPtr args); }

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class WuaCallbacks : IDownloadProgressChangedCallback, IDownloadCompletedCallback,
    IInstallationProgressChangedCallback, IInstallationCompletedCallback
{
    void IDownloadProgressChangedCallback.Invoke(IntPtr job, IntPtr args) { }
    void IDownloadCompletedCallback.Invoke(IntPtr job, IntPtr args) { }
    void IInstallationProgressChangedCallback.Invoke(IntPtr job, IntPtr args) { }
    void IInstallationCompletedCallback.Invoke(IntPtr job, IntPtr args) { }
}
