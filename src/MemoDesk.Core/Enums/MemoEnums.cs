namespace MemoDesk.Core.Enums;

public enum MemoItemType
{
    Note = 0,
    Task = 1,
    Checklist = 2
}

public enum NoteColorPreset
{
    Yellow = 0,
    Blue = 1,
    Green = 2,
    Pink = 3,
    Custom = 4
}

public enum TaskPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3
}

public enum MemoTaskStatus
{
    Pending = 0,
    InProgress = 1,
    Completed = 2,
    Cancelled = 3
}

public enum ShareAccessMode
{
    ReadOnly = 0,
    ReadWrite = 1
}

public enum ThemePreference
{
    Light = 0,
    Dark = 1,
    System = 2
}

public enum WidgetSizePreset
{
    Compact = 0,
    Medium = 1,
    Large = 2
}
