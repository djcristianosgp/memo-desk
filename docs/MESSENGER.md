# Mensageria P2P na Rede Local (E2EE) — MemoDesk

## 1. Arquitetura Descentralizada
O sistema de mensagens do MemoDesk não depende de servidor central. Cada instância do aplicativo em execução na rede local atua simultaneamente como cliente e servidor (`MemoDesk.Network.P2pMessengerService`):

- **Descoberta Automática (UDP `5086`)**: cada instância anuncia periodicamente seu `PeerId`, `UserName`, porta HTTP P2P e chave pública (`PublicKeyBase64`) na sub-rede local, além de permitir conexão manual via IP e porta (`GET /p2p/ping`).
- **Transporte P2P (HTTP Kestrel, porta padrão `5087`)**: restrito exclusivamente a endereços privados da rede local (RFC 1918 / loopback).

---

## 2. Criptografia Ponta a Ponta (E2EE)
Implementada em `MemoDesk.Core.Security.E2eeCrypto`:

1. **Identidade**: cada instalação gera e persiste um par de chaves assimétricas **ECDH P-256 (`nistP256`)** em `settings.json`.
2. **Conversas Individuais (1:1)**:
   - O remetente deriva uma chave simétrica AES-256 via `ECDiffieHellman.DeriveKeyFromHash(..., SHA256)` usando a chave pública do destinatário.
   - O payload (texto, arquivo ou nota compartilhada) é cifrado com **AES-256-GCM** usando nonce aleatório de 96 bits e tag de autenticação de 128 bits.
3. **Grupos**:
   - Na criação do grupo, é gerada uma chave simétrica aleatória de 256 bits (`GroupKey`).
   - Cada membro recebe o convite (`/p2p/group-invite`) contendo a `GroupKey` cifrada individualmente pelo canal 1:1 ECDH.
   - As mensagens do grupo são cifradas com a `GroupKey` via AES-256-GCM.

---

## 3. Recursos e Rastreabilidade
- **Tipos de mensagem**: Texto, Arquivos (salvos em `%LOCALAPPDATA%\MemoDesk\Attachments\Chat\`) e Notas Compartilhadas (com permissão `Somente leitura` ou `Leitura e escrita` e revogação pelo remetente).
- **Regra estrita de privacidade**: Notas privadas nunca são expostas nem listadas na rede; outro usuário só visualiza ou edita uma nota quando ela é explicitamente compartilhada com ele e enquanto o acesso não for revogado.
- **Presença e Perfil**: Status `Online`, `Ausente` (automático ao bloquear o Windows), `Ocupado` (silencia notificações) e `Offline` (somente quando o app está fechado), além de foto de perfil.
- **Datas e horas**: Registro persistido em SQLite (`ChatMessages`) com `SentAtUtc` (envio) e `ReceivedAtUtc` (confirmação de entrega retornada pelo destinatário em `DeliveryAckDto`).
