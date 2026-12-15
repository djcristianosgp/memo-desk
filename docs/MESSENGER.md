# MemoDesk Messenger — Arquitetura P2P, Segurança e Colaboração

## 1. Arquitetura Descentralizada e Serviços
O MemoDesk Messenger opera inteiramente em rede local (P2P), sem servidores externos ou dependência de nuvem. As responsabilidades são divididas entre os módulos:

- **`MemoDesk.Core`**:
  - `E2eeCrypto`: ECDH P-256 + HKDF-SHA256, ECDSA P-256 (assinatura e verificação), AES-256-GCM, proteção local via Windows DPAPI (`ProtectedData`), cálculo de *fingerprint* e SHA-256.
  - Entidades relacionais: `ChatContact`, `ChatConversation`, `ChatConversationMember`, `ChatMessage`, `ChatMessageReceipt`, `ChatAttachment`, `ChatOutbox`, `ChatReaction`, `ChatPinnedMessage`.
  - Contratos: `IChatIdentityService`, `IContactService`, `IChatRepository`, `ICollaborationService`, `IP2pMessengerService`.
- **`MemoDesk.Infrastructure`**:
  - `ChatIdentityService`: inicializa e protege chaves privadas com DPAPI (`CurrentUser`) e migra chaves legadas transparentemente.
  - `ContactService`: gerencia confiança de contatos (`Untrusted`, `Trusted`, `KeyChanged`, `Blocked`) e alerta alterações de chave pública.
  - `CollaborationService`: cria tarefas reais no `IMemoRepository` a partir de mensagens do chat.
  - `ChatRepository`: persistência SQLite com paginação, pesquisa, outbox, recibos individuais, reações, fixação e membros.
- **`MemoDesk.Network`**:
  - `P2pMessengerService`: descoberta UDP (`5086`), servidor HTTP Kestrel P2P (`5087`) restrito a IPs privados (RFC 1918 / loopback), validação de assinatura ECDSA e janela anti-replay (`±15 min`), worker de `ChatOutbox` com *backoff* exponencial e transferência de arquivos em blocos criptografados de 64 KB (`/p2p/file-chunk`) com verificação SHA-256.
- **`MemoDesk.App`**:
  - `MessengerViewModel`, `MainWindow`, `CreateTaskFromMessageWindow`, `QuickMessageWindow` (acessível pela bandeja do Windows) e notificações configuráveis (horário de silêncio, ocultar prévia e silenciar conversa).

---

## 2. Segurança e Criptografia (Fase 0)
1. **Identidade Autenticada**:
   - Par **ECDH P-256** para acordo de chaves e par **ECDSA P-256** para assinatura digital de envelopes.
   - Chaves privadas protegidas em repouso com **Windows DPAPI**.
   - *Fingerprint* SHA-256 exibido ao usuário e verificado em cada contato; alterações inesperadas marcam o contato como `KeyChanged` e disparam alerta.
2. **Envelopes Cifrados e Anti-Replay**:
   - Derivação simétrica via **HKDF-SHA256** (`MemoDesk-E2EE-v2`).
   - Cifragem autenticada **AES-256-GCM** (nonce 96 bits, tag 128 bits).
   - Assinatura **ECDSA** sobre `(MessageId | ConversationId | SentAtUtc | Ciphertext)` e validação de janela temporal contra replay.
3. **Entrega Confiável (`ChatOutbox`)**:
   - Toda mensagem é persistida antes do envio.
   - Falhas de entrega (peer offline) são enfileiradas na `ChatOutbox` com *backoff* exponencial (5s até 300s) e retomadas automaticamente após reinicialização.
   - Recibos individuais (`ChatMessageReceipt`) por participante em grupos e canais.
4. **Transferência de Arquivos em Blocos**:
   - Arquivos são divididos em blocos de 64 KB, cifrados individualmente, enviados via `/p2p/file-chunk` e validados por SHA-256 ao final.
5. **Rotação de Chave de Grupo**:
   - Ao remover um participante via `RotateGroupKeyAndRemoveMemberAsync`, uma nova chave AES-256 é gerada (`KeyVersion++`) e redistribuída apenas aos membros ativos.

---

## 3. Colaboração e Produtividade
- **Notas compartilhadas**: modos `Somente leitura` e `Leitura e escrita`, revogação imediata pelo remetente e regra estrita impedindo acesso a notas privadas.
- **Checklists compartilhados**: envio de checklists estruturados na conversa.
- **Tarefas a partir de mensagens**: `CreateTaskFromMessageWindow` cria uma tarefa real com prioridade, prazo e checklist opcional vinculada à mensagem.
- **Canais permanentes**: suporte a `ConversationType.Channel` com departamento e filtros dedicados na barra lateral.

---

## 4. Limites Conhecidos da Arquitetura P2P
- Como não há servidor intermediário na nuvem, se **remetente e destinatário estiverem offline simultaneamente**, a mensagem permanece na `ChatOutbox` do remetente e será entregue assim que ambos estiverem online na mesma rede local ao mesmo tempo.
- Redes com isolamento de clientes (AP Isolation) ou firewalls restritivos podem exigir liberação das portas UDP `5086` e TCP `5087` ou conexão manual via IP.
