# Auditoria Técnica — MemoDesk Messenger

> Realizada antes da refatoração para identificar riscos de segurança, persistência, entrega e arquitetura no módulo atual.

---

## 1. Inventário Atual
- **Core**: `MessengerEntities.cs`, `MessengerEnums.cs`, `IMessengerServices.cs`, `E2eeCrypto.cs`
- **Infrastructure**: `MemoDeskDbContext.cs`, `ChatRepository.cs`, migrations `AddMessengerTables` e `AddNoteShareGrants`
- **Network**: `P2pMessengerService.cs` (concentra descoberta UDP, servidor Kestrel HTTP, criptografia, envio, grupos, arquivos e edição remota de notas)
- **App**: `MessengerViewModel.cs`, `MainWindow.xaml`, `SharedNoteViewerWindow.xaml`, `App.xaml.cs`, `TrayIconService.cs`
- **Tests**: `MessengerTests.cs`

---

## 2. Problemas Identificados e Riscos

| Área | Problema Identificado | Risco | Solução Proposta |
|---|---|---|---|
| **Identidade e Chaves** | Chaves privadas ECDH armazenadas em texto claro no `settings.json`; ausência de assinatura digital (ECDSA) e verificação de confiança/pareamento. | Alto: spoofing de identidade via UDP ou alteração silenciosa de chave pública (MITM na LAN). | Proteger chaves privadas com **Windows DPAPI** (`ProtectedData`), adicionar **ECDSA P-256** para assinatura de envelopes/beacons, fingerprint SHA-256 e `ChatContact` com `TrustStatus` + detecção de alteração de chave. |
| **Criptografia** | Derivação direta `DeriveKeyFromHash` sem HKDF; ausência de proteção formal contra replay (nonce/ID visto + janela temporal). | Médio/Alto: replay de envelopes capturados na rede local. | Usar **HKDF-SHA256**, envelopes autenticados com assinatura ECDSA, `MessageId` único e registro de replay (`SeenMessageIds`/janela temporal). |
| **Entrega de Mensagens** | Envio direto sem fila persistente (`Outbox`); se o destinatário estiver offline, a mensagem fica `Sent` e nunca é reenviada; grupos marcam `Delivered` ao primeiro ACK. | Alto: perda silenciosa de entrega para usuários offline e falso positivo de entrega em grupos. | Implementar **Outbox persistente** (`ChatOutbox`) com worker em background, backoff exponencial, recuperação pós-reinicialização e recibos individuais (`ChatMessageReceipt`). |
| **Transferência de Arquivos** | Arquivo inteiro lido em memória e enviado como Base64 dentro de JSON em `/p2p/message`. | Alto: alto consumo de memória, falha em arquivos grandes e ausência de retomada/integridade SHA-256. | Transferência por blocos criptografados (`/p2p/file-chunk`), entidade `ChatAttachment` com hash SHA-256, progresso, cancelamento e retomada. |
| **Modelagem SQLite** | Membros de grupo armazenados em `MemberPeerIdsCsv`; carregamento completo de todas as mensagens sem paginação. | Médio: dificuldade de consultas relacionais, falta de papéis/admins e degradação com históricos longos. | Normalizar `ChatConversationMember`, `ChatContact`, `ChatMessageReceipt`, `ChatAttachment`, `ChatOutbox`, `ChatReaction`, `ChatPinnedMessage`, adicionar índices e paginação. |
| **Acoplamento** | `P2pMessengerService` concentra transporte, descoberta, criptografia, regras de negócio e persistência. | Médio: difícil manutenção e evolução para canais e colaboração. | Separar em serviços coesos (`IChatIdentityService`, `IContactService`, `IMessageOutboxService`, `IFileTransferService`, `ICollaborationService`, etc.). |

---

## 3. Ordem Recomendada de Implementação
1. **Fase 0**: DPAPI + ECDSA P-256 + HKDF-SHA256 + Replay protection + Endpoints validados + Outbox persistente + Transferência de arquivos por blocos.
2. **Fase 1**: Entidades relacionais completas, paginação, índices e migration incremental `UpgradeMessengerSchema` preservando dados existentes.
3. **Fase 2**: Contatos/pareamento/bloqueio, edição/exclusão/reações/respostas/fixação/pesquisa em conversas, gestão completa de grupos com rotação de chave e detecção de inatividade.
4. **Fase 3**: Integração com produtividade (notas colaborativas, compartilhamento de checklists, transformar mensagem em tarefa e compartilhamento de tarefas).
5. **Fases 4–5 e UI**: Notificações configuráveis, canais permanentes, UI refatorada e janela rápida pela bandeja.
6. **Testes e Documentação**: Suíte abrangente de segurança, entrega, arquivos, colaboração e atualização da documentação.
