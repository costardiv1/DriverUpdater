# Driver Updater

Atualizador de drivers para Windows 10/11, feito em C# + WPF (.NET 8).
Só usa fontes oficiais: os drivers vêm do **Windows Update** (assinados e validados pela Microsoft).

## O que ele faz

1. **Escaneia** os drivers instalados (WMI `Win32_PnPSignedDriver`): dispositivo, fabricante, versão, data e assinatura.
   Drivers com mais de 3 anos aparecem destacados.
2. **Encontra dispositivos com problema** (`Win32_PnPEntity` com `ConfigManagerErrorCode <> 0`): sem driver (código 28),
   driver corrompido (39), parado por erro (43) etc., com a descrição do problema e o Hardware ID para copiar.
3. **Procura atualizações** de driver no Windows Update (API do Windows Update Agent, critério `Type='Driver'`)
   e associa cada uma ao dispositivo instalado (por Hardware ID, ou pelo nome do modelo se não achar).
   As que resolvem um dispositivo com problema aparecem primeiro, em verde.
4. **Antes de instalar**, cria um ponto de restauração e exporta todos os drivers de terceiros com `pnputil /export-driver`
   para `Documentos\DriverUpdater\Backups\<data>`.
5. **Instala** as atualizações marcadas (download + instalação pelo WUA) e avisa se precisa reiniciar.
6. Guarda um **histórico** em `%LocalAppData%\DriverUpdater\history.json` e permite **restaurar um backup**
   (`pnputil /add-driver *.inf /subdirs /install`).

## Requisitos

- Windows 10 1809+ ou Windows 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Rodar como **administrador** (o `app.manifest` já pede elevação ao abrir)
- Para o ponto de restauração: Proteção do Sistema ativada no C:

## Como rodar

```powershell
git clone <repo>
cd DriverUpdater
dotnet run --project src/DriverUpdater.App
```

Gerar um executável único:

```powershell
dotnet publish src/DriverUpdater.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
# saída: src/DriverUpdater.App/bin/Release/net8.0-windows/win-x64/publish/DriverUpdater.exe
```

Testes (rodam em qualquer sistema):

```powershell
dotnet test
```

## Estrutura

```
src/
  DriverUpdater.Core/        lógica, sem interface
    Models/                  InstalledDriver, ProblemDevice, DeviceErrorCodes, DriverUpdate, HistoryEntry...
    Services/
      DriverScanner.cs         inventário via WMI
      DeviceProblemScanner.cs  dispositivos sem driver/com erro
      WindowsUpdateService.cs  busca/instalação via COM do Windows Update (thread STA)
      BackupService.cs         backup/restauração com pnputil
      RestorePointService.cs   ponto de restauração via WMI
      HistoryService.cs        histórico em JSON
  DriverUpdater.App/         interface WPF (MVVM com CommunityToolkit.Mvvm)
tests/
  DriverUpdater.Tests/       testes xUnit (associação de drivers, dispositivos com problema, histórico)
```

## Limitações conhecidas

- O Windows Update nem sempre tem a versão **mais nova** do fabricante. Ele tem a versão validada.
  Para placa de vídeo (NVIDIA/AMD/Intel) normalmente o site do fabricante tem versões mais recentes.
- O Windows cria no máximo um ponto de restauração a cada 24 h (por padrão). Nesse caso ele responde
  com sucesso sem criar um novo.
- Em PCs de empresa com WSUS/Intune, o programa consulta o Windows Update público direto
  (`ServerSelection = ssWindowsUpdate`), o que pode ser bloqueado por política.
- Se o Windows Update não tiver o driver de um dispositivo com problema, o programa não baixa de outras fontes:
  ele mostra o Hardware ID para você procurar no site do fabricante.

## Ideias para evoluir

- Ocultar/ignorar uma atualização específica
- Agendar uma verificação semanal (Agendador de Tarefas) com notificação
- Consultar as ferramentas dos fabricantes (Intel DSA, Dell Command Update, Lenovo System Update)
