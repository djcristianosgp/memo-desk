# Banco de Dados e Persistência — MemoDesk

## 1. Localização dos Dados

Todos os dados do usuário são armazenados fora da pasta de instalação, em:

`%LOCALAPPDATA%\MemoDesk\`

- `Data\memodesk.db`: Banco SQLite principal (modo WAL ativado).
- `Attachments\Images\`: Imagens embutidas nas notas.
- `Attachments\Files\`: Arquivos anexados.
- `Backups\`: Backups automáticos e manuais (`memodesk-yyyyMMdd-HHmmss-motivo.db`).
- `Logs\`: Logs estruturados via Serilog.
- `Cache\`: Arquivos temporários de atualização e pré-visualização.
- `Settings\settings.json`: Preferências do aplicativo.

---

## 2. Modelo Relacional

- **Categories** (`Id`, `Name`, `ColorHex`, `SortOrder`, `CreatedAtUtc`)
- **MemoItems** (`Id`, `Type`, `Title`, `PlainTextContent`, `RichContent`, `CategoryId`, `Tags`, `ColorPreset`, `BackgroundHex`, `HeaderHex`, `TextHex`, `FontFamily`, `FontSize`, `WidgetLeft`, `WidgetTop`, `WidgetWidth`, `WidgetHeight`, `WidgetOpacity`, `IsAlwaysOnTop`, `IsWidgetOpen`, `IsCollapsed`, `CollapseOnFocusLoss`, `IsPinned`, `IsFavorite`, `IsArchived`, `IsDeleted`, `DeletedAtUtc`, `DueDateUtc`, `ReminderAtUtc`, `CompletedAtUtc`, `Priority`, `TaskStatus`, `IsShared`, `ShareMode`, `ShareToken`, `Version`, `CreatedAtUtc`, `UpdatedAtUtc`)
- **ChecklistItems** (`Id`, `MemoItemId`, `Text`, `IsCompleted`, `SortOrder`, `CreatedAtUtc`, `CompletedAtUtc`) — `CASCADE` ao excluir `MemoItem`.
- **MemoAttachments** (`Id`, `MemoItemId`, `FileName`, `StoredRelativePath`, `ContentType`, `SizeBytes`, `IsInlineImage`, `CreatedAtUtc`) — `CASCADE` ao excluir `MemoItem`.

---

## 3. Segurança e Integridade

1. **Backup pré-migração**: Antes de aplicar qualquer migration do EF Core, o `DatabaseInitializer` cria um backup automático se `memodesk.db` já existir.
2. **Escritas serializadas**: `MemoRepository` utiliza `SemaphoreSlim` + `PRAGMA busy_timeout=5000` para impedir corrupção por escritas concorrentes.
3. **Recuperação automática**: Caso `memodesk.db` esteja corrompido na abertura, o arquivo é movido para `Backups\corrupt-*.db` e restaurado a partir do último backup válido.
4. **Política de retenção**: Mantém os 15 backups mais recentes por padrão (configurável).
