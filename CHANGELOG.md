# Changelog

Todas as mudanças notáveis no **MemoDesk** serão documentadas neste arquivo.
O formato segue o padrão [Keep a Changelog](https://keepachangelog.com/pt-BR/1.0.0/) e [Versionamento Semântico](https://semver.org/lang/pt-BR/).

## [1.2.0] - 2026-12-15

### Added
- **Identidade Criptográfica Autenticada**: chaves ECDSA P-256 + ECDH P-256 protegidas em repouso via Windows DPAPI, *fingerprint* SHA-256 e detecção automática de alteração de chave pública (`ContactKeyChanged`).
- **Entrega Confiável (`ChatOutbox`)**: persistência pré-envio, fila com *backoff* exponencial para usuários offline e recibos individuais por participante (`ChatMessageReceipt`).
- **Transferência de Arquivos em Blocos**: streaming criptografado em chunks de 64 KB (`/p2p/file-chunk`) com validação de integridade SHA-256 e barra de progresso.
- **Produtividade no Messenger**: compartilhamento de checklists e tarefas, criação de tarefas diretamente de mensagens (`CreateTaskFromMessageWindow`), canais permanentes por departamento, respostas, edição, exclusão lógica, reações, fixação, pesquisa no histórico e paginação.
- **Notificações Avançadas e Mensagem Rápida**: janela `QuickMessageWindow` na bandeja do Windows, horário de silêncio (Não perturbe), opção de ocultar prévia nas notificações e silenciamento por conversa.
- **Migration `UpgradeMessengerSchema`**: evolução relacional completa do schema SQLite preservando dados existentes.

## [0.1.0] - 2026-12-15

### Added
- Estrutura inicial da solução em .NET 10 LTS e WPF com arquitetura modular (`Core`, `Infrastructure`, `Network`, `Updater`, `App`, `Tests`).
- Design System **MemoDesk Fluent** com suporte nativo a tema claro e tema escuro.
- Banco de dados SQLite com Entity Framework Core e armazenamento persistente em `%LOCALAPPDATA%\MemoDesk\`.
- Central de Organização com navegação lateral, pesquisa, filtros, indicadores de produtividade e visualização em grade/lista.
- Sistema completo de notas ricas, tarefas com prioridade/prazo e checklists com barra de progresso automática.
- Widgets flutuantes independentes na área de trabalho com persistência de posição, suporte multi-monitor, opacidade, fixar no topo e recolher.
- Compartilhamento de notas na rede local via servidor HTTP embutido com modos Somente Leitura e Leitura/Escrita, tokens revogáveis e controle de concorrência otimista.
- Sistema de mensageria P2P descentralizada na rede local com criptografia ponta a ponta (ECDH P-256 + AES-256-GCM), grupos, troca de arquivos, compartilhamento de notas e registro de data/hora de envio e recepção.
- Assistente de configuração inicial para novas instalações (usuário, tema, categorias e senha opcional para notas).
- Integração com Windows: bandeja do sistema, atalhos globais configuráveis, inicialização com o Windows e instância única.
- Atualizador automático via GitHub Releases com barra de progresso, verificação ao iniciar/a cada hora, validação SHA-256 e janela de novidades.
- Pipelines CI/CD e geração de instalador Inno Setup via GitHub Actions.
