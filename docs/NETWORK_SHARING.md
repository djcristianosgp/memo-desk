# Compartilhamento na Rede Local — MemoDesk

## 1. Arquitetura
- Servidor HTTP Kestrel embutido (`MemoDesk.Network.LocalShareServer`), iniciado **somente** quando existe pelo menos uma nota com `IsShared == true`.
- Endpoints:
  - `GET /share/{id}?token=...` — Página web responsiva para visualização/edição na rede local.
  - `GET /api/share/{id}?token=...` — Payload JSON da nota.
  - `PUT /api/share/{id}?token=...` — Atualização (exige `ShareAccessMode.ReadWrite` e `ExpectedVersion`).

## 2. Segurança
- Apenas endereços de loopback ou redes privadas RFC 1918 (`10.x`, `172.16-31.x`, `192.168.x`, `169.254.x`) são aceitos.
- Sem UPnP ou exposição automática à internet.
- Validação de cabeçalho `Origin` em requisições de escrita (proteção CSRF).
- Tokens aleatórios de 192 bits revogáveis a qualquer momento.

## 3. Concorrência Otimista
- Cada nota possui um campo `Version` incremental.
- Caso um cliente na rede tente salvar sobre uma versão desatualizada, o servidor retorna `409 Conflict` com ambos os estados para resolução segura sem sobrescrita silenciosa.
