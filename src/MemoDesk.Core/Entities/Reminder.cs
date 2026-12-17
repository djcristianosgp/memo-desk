using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Entities;

public sealed class Reminder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime RemindAtUtc { get; set; }
    public ReminderRecurrence Recurrence { get; set; } = ReminderRecurrence.None;
    public bool IsCompleted { get; set; }
    public DateTime? LastTriggeredAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool IsDue => !IsCompleted && RemindAtUtc <= DateTime.UtcNow;

    public DateTime RemindAtLocal => RemindAtUtc.Kind == DateTimeKind.Utc
        ? RemindAtUtc.ToLocalTime()
        : DateTime.SpecifyKind(RemindAtUtc, DateTimeKind.Utc).ToLocalTime();

    public string RecurrenceLabel => Recurrence switch
    {
        ReminderRecurrence.Daily => "Diário",
        ReminderRecurrence.Weekly => "Semanal",
        ReminderRecurrence.Monthly => "Mensal",
        _ => "Uma vez"
    };

    public string StatusLabel => IsCompleted
        ? "Concluído"
        : (IsDue ? "Disparado / Pendente" : "Agendado");
}
