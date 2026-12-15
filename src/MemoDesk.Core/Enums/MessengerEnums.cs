namespace MemoDesk.Core.Enums;

public enum ChatMessageKind
{
    Text = 0,
    File = 1,
    NoteShare = 2,
    ChecklistShare = 3,
    TaskShare = 4,
    Announcement = 5
}

public enum MessageDeliveryStatus
{
    Sending = 0,
    Sent = 1,
    Delivered = 2,
    Failed = 3,
    Draft = 4,
    Queued = 5,
    Read = 6
}

public enum UserPresenceStatus
{
    Online = 0,
    Away = 1,
    Busy = 2,
    Offline = 3
}

public enum ContactTrustStatus
{
    Untrusted = 0,
    Trusted = 1,
    KeyChanged = 2,
    Blocked = 3
}

public enum ConversationType
{
    Direct = 0,
    Group = 1,
    Channel = 2
}

public enum ConversationMemberRole
{
    Member = 0,
    Moderator = 1,
    Admin = 2
}

public enum FileTransferStatus
{
    Pending = 0,
    InProgress = 1,
    Completed = 2,
    Failed = 3,
    Cancelled = 4
}

public enum StartupWindowMode
{
    Normal = 0,
    Minimized = 1,
    Maximized = 2,
    Tray = 3
}
