# Driver Updater

Atualizador de drivers para Windows 10/11, feito em C# + WPF (.NET 8).
Só usa fontes oficiais: os drivers vêm do **Windows Update** (assinados e validados pela Microsoft).

![Visão geral](docs/visao-geral.png)
![Andamento de cada driver](docs/progresso.png)

*Imagens com dados de exemplo.*

## O que ele faz

1. **Escaneia** os drivers instalados (WMI `Win32_PnPSignedDriver`): dispositivo, fabricante, versão, data e assinatura.
   Drivers com mais de 3 anos aparecem destacados.
2. **Encontra dispositivos com problema** (`Win32_PnPEntity` com `ConfigManagerErrorCode <> 0`): sem driver (código 28),
   driver corrompido (39), parado por erro (43) etc., com a descrição do problema e o Hardware ID para copiar.
3. **Procura atualizações** de driver no Windows Update (API do Windows Update Agent, critério `Type='Driver'`)
   e associa cada uma ao dispositivo instalado (por Hardware ID, ou pelo nome do modelo se não achar).
   As que resolvem um dispositivo com problema aparecem primeiro, com o aviso "Corrige".
4. **Antes de instalar**, cria um ponto de restauração e exporta todos os drivers de terceiros com `pnputil /export-driver`
   para `Documentos\DriverUpdater\Backups\<data>`.
5. **Instala** as atualizações marcadas uma por vez, mostrando o andamento de cada driver
   (MB baixados, porcentagem e tempo), e avisa se precisa reiniciar.
6. Guarda um **histórico** em `%LocalAppData%\DriverUpdater\history.json` e permite **restaurar um backup**
   (`pnputil /add-driver *.inf /subdirs /install`).

## Download

Baixe o **`DriverUpdater-<versão>.exe`** na página de [Releases](https://github.com/costardiv1/DriverUpdater/releases/latest) e execute.
É um arquivo único, com o .NET embutido: não precisa instalar nada.
O `DriverUpdater.exe`, sem versão, é o mesmo programa: o nome fixo serve para o link do `autounattend.xml`.

- O Windows vai pedir permissão de **administrador** (necessária para instalar drivers).
- Como o .exe não tem assinatura digital, o SmartScreen pode mostrar *"O Windows protegeu o computador"*:
  clique em **Mais informações → Executar assim mesmo**.

### Publicar uma versão nova

O GitHub Actions compila num Windows, roda os testes e cria a Release com o .exe. Dá para disparar de dois jeitos:

- **Pelo site:** aba **Actions** → **Build** → **Run workflow**, digite a versão (ex.: `v0.3.0`) e confirme.
- **Por tag:** `git tag v0.3.0` e `git push origin v0.3.0`.

Cada push na `main` também gera o .exe como *artifact* na aba **Actions** (útil para testar antes de lançar).

## Modo silencioso

```
DriverUpdater.exe /silent [/restart] [/nobackup] [/log arquivo]
```

| Opção | O que faz |
| --- | --- |
| `/silent` | Procura e instala todos os drivers sem abrir janela |
| `/restart` | Reinicia se algum driver pedir e continua depois, em até 3 rodadas |
| `/nobackup` | Não cria ponto de restauração nem backup |
| `/log arquivo` | Onde gravar o registro (padrão: `C:\ProgramData\DriverUpdater\silent.log`) |

Códigos de saída: `0` sucesso, `3010` precisa reiniciar (ou já está reiniciando), `1` falha, `2` opção inválida.
Num `.bat`, use `start /wait` para esperar terminar.

A continuação usa uma tarefa agendada que roda como SYSTEM e se apaga sozinha. O `.exe` precisa continuar na mesma
pasta até o fim. As instalações desse modo ficam no registro, não na página Histórico.

### No autounattend.xml (Windows 10 e 11)

Dentro do componente `Microsoft-Windows-Shell-Setup`, na fase `oobeSystem`, com uma conta de administrador:

```xml
<FirstLogonCommands>
  <SynchronousCommand wcm:action="add">
    <Order>1</Order>
    <CommandLine>powershell -NoProfile -Command "foreach ($i in 1..30) { curl.exe -fL -o C:\Windows\Temp\DriverUpdater.exe https://github.com/costardiv1/DriverUpdater/releases/latest/download/DriverUpdater.exe; if ($LASTEXITCODE -eq 0) { break }; Start-Sleep 10 }"</CommandLine>
  </SynchronousCommand>
  <SynchronousCommand wcm:action="add">
    <Order>2</Order>
    <CommandLine>C:\Windows\Temp\DriverUpdater.exe /silent /nobackup /restart /log C:\drivers.log</CommandLine>
  </SynchronousCommand>
</FirstLogonCommands>
```

Deixe o `/silent` como **último** comando, por causa do reinício. O primeiro comando tenta por
uns 5 minutos, até a rede subir. O programa precisa de internet: se o Windows não reconhecer
a placa de rede, coloque o driver dela na pasta `$WinPEDriver$` do pendrive.

## Requisitos (para compilar)

- Windows 10 1809+ ou Windows 11 (para rodar)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Rodar como **administrador** (o `app.manifest` já pede elevação ao abrir)
- Para o ponto de restauração: Proteção do Sistema ativada no C:

## Como rodar

```powershell
git clone <repo>
cd DriverUpdater
dotnet run --project src/DriverUpdater.App
```

Gerar o executável único localmente (o mesmo comando que o GitHub Actions usa):

```powershell
dotnet publish src/DriverUpdater.App -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
# saída: publish/DriverUpdater.exe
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
    Themes/Theme.xaml        cores, ícones e estilos
    Controls/                ícone de traço e anel da visão geral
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
