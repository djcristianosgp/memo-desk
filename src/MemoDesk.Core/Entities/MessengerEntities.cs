using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Entities;

public sealed class ChatConversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public bool IsGroup { get; set; }
    public Guid? PeerId { get; set; }
    public string? PeerPublicKeyBase64 { get; set; }
    public string? GroupKeyBase64 { get; set; }
    public string MemberPeerIdsCsv { get; set; } = string.Empty;
    public int UnreadCount { get; set; }
    public DateTime LastMessageAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<ChatMessage> Messages { get; set; } = [];
}

public sealed class ChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Guid SenderPeerId { get; set; }
    public string SenderName { get; set; } = string.Empty;
    public bool IsOutgoing { get; set; }
    public ChatMessageKind Kind { get; set; } = ChatMessageKind.Text;
    public string TextContent { get; set; } = string.Empty;

    // File Attachment Metadata
    public string? FileName { get; set; }
    public long? FileSizeBytes { get; set; }
    public string? LocalFilePath { get; set; }

    // Shared Note Metadata
    public Guid? SharedNoteId { get; set; }
    public string? SharedNoteTitle { get; set; }
    public string? SharedNoteContent { get; set; }
    public ShareAccessMode SharedNoteMode { get; set; } = ShareAccessMode.ReadOnly;
    public bool IsShareRevoked { get; set; }

    // Timestamps
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReceivedAtUtc { get; set; }
    public MessageDeliveryStatus Status { get; set; } = MessageDeliveryStatus.Sending;

    public ChatConversation? Conversation { get; set; }
}

public sealed class NoteShareGrant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid NoteId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid? RecipientPeerId { get; set; }
    public ShareAccessMode AccessMode { get; set; } = ShareAccessMode.ReadOnly;
    public bool IsRevoked { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAtUtc { get; set; }
}

public sealed record DiscoveredPeer(
    Guid PeerId,
    string UserName,
    string IpAddress,
    int MessengerPort,
    string PublicKeyBase64,
    DateTime LastSeenUtc,
    UserPresenceStatus Status = UserPresenceStatus.Online,
    string? AvatarBase64 = null)
{
    public bool IsOnline => Status != UserPresenceStatus.Offline;

    public string StatusLabel => Status switch
    {
        UserPresenceStatus.Online => "Online",
        UserPresenceStatus.Away => "Ausente",
        UserPresenceStatus.Busy => "Ocupado",
        _ => "Offline"
    };

    public string StatusColorHex => Status switch
    {
        UserPresenceStatus.Online => "#15803D",
        UserPresenceStatus.Away => "#B45309",
        UserPresenceStatus.Busy => "#BA1A1A",
        _ => "#777584"
    };
}
