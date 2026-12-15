# Atualização Automática — MemoDesk

## 1. Fluxo
1. Consulta pública via HTTPS em `https://api.github.com/repos/djcristianosgp/memo-desk/releases/latest` (sem necessidade de token).
2. Comparação **SemVer** real (`MemoDesk.Updater.SemVer`).
3. Download do `MemoDesk-Setup-x64.exe` e `checksums.sha256` para `%LOCALAPPDATA%\MemoDesk\Cache\`.
4. Validação obrigatória do hash **SHA-256** antes da execução.
5. Lançamento do script externo em PowerShell que aguarda o encerramento do processo atual, executa o instalador Inno Setup (`/VERYSILENT /NORESTART`) e reinicia o MemoDesk com `--updated`.
6. Exibição da janela de Novidades (`WhatsNewWindow`) com base no `CHANGELOG.md`.

## 2. Preservação de Dados
O instalador grava apenas em `{autopf}\MemoDesk` e **nunca** altera `%LOCALAPPDATA%\MemoDesk\`.
