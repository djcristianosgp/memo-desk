# MemoDesk

> Notas, tarefas e checklists sempre à mão, diretamente na área de trabalho do Windows.

[![CI](https://github.com/djcristianosgp/memo-desk/actions/workflows/ci.yml/badge.svg)](https://github.com/djcristianosgp/memo-desk/actions/workflows/ci.yml)

## Visão Geral
O **MemoDesk** é um aplicativo desktop nativo para Windows 10/11 construído em **C# / .NET 10 LTS / WPF** com identidade **Fluent Design**, composto por dois ambientes integrados:
- **Central de Organização**: gerencie notas ricas, tarefas, checklists, categorias, backups e compartilhamentos em um só lugar.
- **Widgets Flutuantes Independentes**: abra qualquer nota ou checklist diretamente na área de trabalho, com suporte a múltiplos monitores, opacidade, fixação no topo e salvamento automático.

## Recursos Principais
- Tema claro e tema escuro inspirados no Windows 11 Mica.
- Persistência local segura em SQLite (`%LOCALAPPDATA%\MemoDesk\`) com backup automático e restauração.
- Compartilhamento seletivo na rede local (Somente Leitura / Leitura e Escrita) com tokens revogáveis e controle de concorrência otimista.
- Mensageria P2P descentralizada na rede local (estilo MSN) com criptografia ponta a ponta (ECDH P-256 + AES-256-GCM), grupos, envio de arquivos, compartilhamento de notas e registro de data/hora de envio e recepção.
- Assistente de configuração inicial para novas instalações (perfil de usuário, tema, categorias e senha opcional para notas).
- Integração com bandeja do sistema, atalhos globais configuráveis (`Ctrl+Alt+N`, `Ctrl+Alt+C`, `Ctrl+Shift+M`) e inicialização com o Windows.
- Atualizador automático via GitHub Releases com validação SHA-256.

## Desenvolvimento e Build
Pré-requisitos: **.NET 10 SDK** (Windows).

```powershell
dotnet restore MemoDesk.sln
dotnet build MemoDesk.sln --configuration Release
dotnet test src/MemoDesk.Tests/MemoDesk.Tests.csproj --configuration Release
```

## Documentação
- [Análise do Protótipo Stitch](docs/DESIGN_ANALYSIS.md)
- [Arquitetura](docs/ARCHITECTURE.md)
- [Banco de Dados e Persistência](docs/DATABASE.md)
- [Compartilhamento em Rede Local](docs/NETWORK_SHARING.md)
- [Mensageria P2P (E2EE)](docs/MESSENGER.md)
- [Atualizador Automático](docs/UPDATER.md)
- [Changelog](CHANGELOG.md)

## Licença
MIT — consulte [LICENSE](LICENSE).
