using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;

namespace MemoDesk.Infrastructure.Services;

public sealed class CollaborationService(
    IMemoRepository memoRepo,
    INoteSyncBus syncBus) : ICollaborationService
{
    public async Task<MemoItem> CreateTaskFromMessageAsync(
        ChatMessage sourceMessage,
        string title,
        string description,
        TaskPriority priority,
        DateTime? dueDateUtc,
        IEnumerable<string>? checklistItems = null,
        CancellationToken ct = default)
    {
        var scheme = NoteColorPalette.GetScheme(NoteColorPreset.Blue);
        var items = (checklistItems ?? [])
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select((t, i) => new ChecklistItem
            {
                Id = Guid.NewGuid(),
                Text = t.Trim(),
                SortOrder = i + 1
            })
            .ToList();

        var task = new MemoItem
        {
            Type = MemoItemType.Task,
            Title = string.IsNullOrWhiteSpace(title) ? "Nova tarefa da conversa" : title.Trim(),
            PlainTextContent = string.IsNullOrWhiteSpace(description)
                ? $"Origem: {sourceMessage.SenderName} ({sourceMessage.SentAtUtc.ToLocalTime():dd/MM/yyyy HH:mm})\n\n{sourceMessage.TextContent}"
                : description.Trim(),
            Priority = priority,
            TaskStatus = MemoTaskStatus.Pending,
            DueDateUtc = dueDateUtc,
            ColorPreset = scheme.Preset,
            BackgroundHex = scheme.BackgroundHex,
            HeaderHex = scheme.HeaderHex,
            TextHex = scheme.TextHex,
            ChecklistItems = items
        };

        var created = await memoRepo.CreateAsync(task, ct);
        syncBus.Publish(created.Id, NoteChangeKind.Created, "messenger-collaboration");
        return created;
    }
}
