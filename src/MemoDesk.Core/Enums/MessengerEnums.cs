namespace MemoDesk.Core.Enums;

public enum ChatMessageKind
{
    Text = 0,
    File = 1,
    NoteShare = 2
}

public enum MessageDeliveryStatus
{
    Sending = 0,
    Sent = 1,
    Delivered = 2,
    Failed = 3
}

public enum UserPresenceStatus
{
    Online = 0,
    Away = 1,
    Busy = 2,
    Offline = 3
}
