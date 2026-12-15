# Arquitetura do MemoDesk

## 1. Visão Geral

O **MemoDesk** é uma aplicação desktop nativa para Windows desenvolvida em **C# / .NET 10 LTS / WPF**, seguindo o padrão **MVVM** (`CommunityToolkit.Mvvm`), injeção de dependência (`Microsoft.Extensions.DependencyInjection` + `Microsoft.Extensions.Hosting`) e persistência local em **SQLite** via **Entity Framework Core**.

---

## 2. Estrutura de Projetos e Dependências

```text
MemoDesk.sln
├── src/
│   ├── MemoDesk.Core            (Sem dependências externas de UI/Infra; domínio, contratos e regras)
│   ├── MemoDesk.Infrastructure  (Depende de Core; EF Core + SQLite, arquivos, anexos, backup, configurações)
│   ├── MemoDesk.Network         (Depende de Core; ASP.NET Core Minimal API para compartilhamento LAN)
│   ├── MemoDesk.Updater         (Depende de Core; verificação SemVer, download HTTPS, SHA-256, lançador externo)
│   ├── MemoDesk.App             (Depende de Core, Infrastructure, Network, Updater; WPF, MVVM, Widgets, Tray)
│   └── MemoDesk.Tests           (Depende de Core, Infrastructure, Network, Updater; xUnit)
```

### Regra de Dependência
- Nenhuma dependência circular é permitida.
- `MemoDesk.Core` contém apenas entidades, enums, DTOs, exceções de domínio e interfaces (`INoteRepository`, `IBackupService`, `ILocalShareServer`, `IUpdateService`, `ISettingsService`, etc.).
- `MemoDesk.App` coordena a UI (Central de Organização + Widgets Flutuantes) e conecta ambos ao mesmo estado de dados reativo através de serviços singleton de domínio/aplicação (`INoteSyncBus` / `IMessenger` + repositórios assíncronos).

---

## 3. Persistência e Dados do Usuário

Todos os dados persistentes residem **obrigatoriamente fora da pasta de instalação**, em:

```text
%LOCALAPPDATA%\MemoDesk\
├── Data\
│   └── memodesk.db
├── Attachments\
│   ├── Images\
│   └── Files\
├── Backups\
├── Logs\
├── Cache\
└── Settings\
    └── settings.json
```

- **Migrações**: EF Core Migrations aplicadas automaticamente na inicialização, precedidas de backup automático de segurança caso o banco já exista.
- **WAL Mode & Concorrência**: SQLite configurado com `Journal Mode=WAL` e `BusyTimeout`, com todas as escritas serializadas pelo processo principal do MemoDesk (inclusive escritas vindas da rede local via `MemoDesk.Network`).
- **Retenção de Backups**: Política configurável (padrão: manter os últimos 15 backups automáticos).

---

## 4. Sincronização Central ↔ Widgets

- A Central de Organização e cada `FloatingWidgetWindow` compartilham o mesmo `INoteSyncService` (baseado em `WeakReferenceMessenger` do `CommunityToolkit.Mvvm`).
- Ao editar uma nota ou marcar um item de checklist em um widget, a alteração é salva com debounce no SQLite e publicada no barramento de eventos em memória, atualizando instantaneamente a Central (e vice-versa).
- O `IWidgetManagerService` garante **instância única de widget por nota** (`Dictionary<Guid, FloatingWidgetWindow>`), impedindo janelas duplicadas e restaurando posições seguras em cenários multi-monitor / mudança de DPI.

---

## 5. Compartilhamento em Rede Local (`MemoDesk.Network`)

- Servidor HTTP Kestrel embutido (`ASP.NET Core`), iniciado **sob demanda** apenas quando há pelo menos uma nota com `IsShared == true`.
- Cada nota compartilhada possui um `ShareToken` criptograficamente aleatório (revogável) e modo `ReadOnly` ou `ReadWrite`.
- Controle de concorrência otimista via `Version` (inteiro incremental) + `UpdatedAtUtc`. Em caso de conflito, retorna `409 Conflict` preservando ambas as versões para resolução pelo usuário.
- Detalhes completos em [NETWORK_SHARING.md](NETWORK_SHARING.md).

---

## 6. Atualização Automática e Instalador (`MemoDesk.Updater`)

- Consulta a API pública de GitHub Releases (`djcristianosgp/memo-desk`) sem necessidade de autenticação.
- Compara versões usando **SemVer real** (major.minor.patch[-prerelease]).
- Baixa o instalador `MemoDesk-Setup-x64.exe` e `checksums.sha256` via HTTPS, valida o hash SHA-256 antes de executar, fecha o aplicativo com segurança e executa o instalador Inno Setup em modo silencioso/assistido preservando `%LOCALAPPDATA%\MemoDesk\`.
- Após reiniciar com nova versão, exibe a janela de Novidades extraída de `CHANGELOG.md`.
- Detalhes completos em [UPDATER.md](UPDATER.md).
