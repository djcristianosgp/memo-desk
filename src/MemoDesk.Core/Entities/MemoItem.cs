using System.ComponentModel.DataAnnotations;
using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Entities;

public sealed class MemoItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public MemoItemType Type { get; set; } = MemoItemType.Note;
    public string Title { get; set; } = "Nova nota";
    public string PlainTextContent { get; set; } = string.Empty;
    public string RichContent { get; set; } = string.Empty;

    public Guid? CategoryId { get; set; }
    public Category? Category { get; set; }
    public string Tags { get; set; } = string.Empty;

    // Appearance & Typography
    public NoteColorPreset ColorPreset { get; set; } = NoteColorPreset.Yellow;
    public string BackgroundHex { get; set; } = "#FEF9C3";
    public string HeaderHex { get; set; } = "#FEF08A";
    public string TextHex { get; set; } = "#422006";
    public string FontFamily { get; set; } = "Inter";
    public double FontSize { get; set; } = 14.0;

    // Floating Widget Geometry & Behavior
    public double? WidgetLeft { get; set; }
    public double? WidgetTop { get; set; }
    public double WidgetWidth { get; set; } = 340.0;
    public double WidgetHeight { get; set; } = 380.0;
    public double WidgetOpacity { get; set; } = 0.95;
    public bool IsAlwaysOnTop { get; set; }
    public bool IsWidgetOpen { get; set; }
    public bool IsCollapsed { get; set; }
    public bool CollapseOnFocusLoss { get; set; }

    // Organization Flags
    public bool IsPinned { get; set; }
    public bool IsFavorite { get; set; }
    public bool IsArchived { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }

    // Task / Checklist Metadata
    public DateTime? DueDateUtc { get; set; }
    public DateTime? ReminderAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Normal;
    public MemoTaskStatus TaskStatus { get; set; } = MemoTaskStatus.Pending;

    // Local Network Sharing & Optimistic Concurrency
    public bool IsShared { get; set; }
    public ShareAccessMode ShareMode { get; set; } = ShareAccessMode.ReadOnly;
    public string? ShareToken { get; set; }

    [ConcurrencyCheck]
    public int Version { get; set; } = 1;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<ChecklistItem> ChecklistItems { get; set; } = [];
    public ICollection<MemoAttachment> Attachments { get; set; } = [];

    public int CompletedChecklistCount => ChecklistItems.Count(i => i.IsCompleted);
    public int TotalChecklistCount => ChecklistItems.Count;
    public double ChecklistProgressPercent =>
        TotalChecklistCount == 0 ? 0 : Math.Round((double)CompletedChecklistCount / TotalChecklistCount * 100.0, 0);
}
