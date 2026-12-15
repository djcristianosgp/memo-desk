# Changelog

Todas as mudanças notáveis no **MemoDesk** serão documentadas neste arquivo.
O formato segue o padrão [Keep a Changelog](https://keepachangelog.com/pt-BR/1.0.0/) e [Versionamento Semântico](https://semver.org/lang/pt-BR/).

## [0.1.0] - 2026-12-15

### Added
- Estrutura inicial da solução em .NET 10 LTS e WPF com arquitetura modular (`Core`, `Infrastructure`, `Network`, `Updater`, `App`, `Tests`).
- Design System **MemoDesk Fluent** com suporte nativo a tema claro e tema escuro.
- Banco de dados SQLite com Entity Framework Core e armazenamento persistente em `%LOCALAPPDATA%\MemoDesk\`.
- Central de Organização com navegação lateral, pesquisa, filtros, indicadores de produtividade e visualização em grade/lista.
- Sistema completo de notas ricas, tarefas com prioridade/prazo e checklists com barra de progresso automática.
- Widgets flutuantes independentes na área de trabalho com persistência de posição, suporte multi-monitor, opacidade, fixar no topo e recolher.
- Compartilhamento de notas na rede local via servidor HTTP embutido com modos Somente Leitura e Leitura/Escrita, tokens revogáveis e controle de concorrência otimista.
- Integração com Windows: bandeja do sistema, atalhos globais configuráveis, inicialização com o Windows e instância única.
- Atualizador automático via GitHub Releases com validação SHA-256 e janela de novidades.
- Pipelines CI/CD e geração de instalador Inno Setup via GitHub Actions.
