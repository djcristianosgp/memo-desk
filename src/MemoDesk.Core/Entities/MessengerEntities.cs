using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Entities;

public sealed class ChatContact
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PeerId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string? CustomName { get; set; }
    public string? AvatarBase64 { get; set; }
    public string PublicKeyBase64 { get; set; } = string.Empty;
    public string SigningPublicKeyBase64 { get; set; } = string.Empty;
    public string Fingerprint { get; set; } = string.Empty;
    public ContactTrustStatus TrustStatus { get; set; } = ContactTrustStatus.Untrusted;
    public string? LastIpAddress { get; set; }
    public int LastPort { get; set; }
    public DateTime LastSeenAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ChatConversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public bool IsGroup { get; set; }
    public ConversationType Type { get; set; } = ConversationType.Direct;
    public string? Department { get; set; }
    public Guid? PeerId { get; set; }
    public string? PeerPublicKeyBase64 { get; set; }
    public string? GroupKeyBase64 { get; set; }
    public int KeyVersion { get; set; } = 1;
    public string MemberPeerIdsCsv { get; set; } = string.Empty;
    public int UnreadCount { get; set; }
    public bool IsArchived { get; set; }
    public bool IsMuted { get; set; }
    public bool IsPinned { get; set; }
    public bool IsFavorite { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastMessageAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<ChatMessage> Messages { get; set; } = [];
    public ICollection<ChatConversationMember> Members { get; set; } = [];
    public ICollection<ChatPinnedMessage> PinnedMessages { get; set; } = [];
}

public sealed class ChatConversationMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Guid PeerId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public ConversationMemberRole Role { get; set; } = ConversationMemberRole.Member;
    public DateTime JoinedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LeftAtUtc { get; set; }
    public bool IsActive { get; set; } = true;

    public ChatConversation? Conversation { get; set; }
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

    // Shared Note / Checklist / Task Metadata
    public Guid? SharedNoteId { get; set; }
    public string? SharedNoteTitle { get; set; }
    public string? SharedNoteContent { get; set; }
    public ShareAccessMode SharedNoteMode { get; set; } = ShareAccessMode.ReadOnly;
    public bool IsShareRevoked { get; set; }
    public string? SharedChecklistJson { get; set; }
    public Guid? LinkedTaskId { get; set; }

    // Threading & Editing
    public Guid? ReplyToMessageId { get; set; }
    public DateTime? EditedAtUtc { get; set; }
    public DateTime? DeletedAtUtc { get; set; }

    // Timestamps
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReceivedAtUtc { get; set; }
    public MessageDeliveryStatus Status { get; set; } = MessageDeliveryStatus.Sending;

    public ChatConversation? Conversation { get; set; }
    public ICollection<ChatMessageReceipt> Receipts { get; set; } = [];
    public ICollection<ChatAttachment> Attachments { get; set; } = [];
    public ICollection<ChatReaction> Reactions { get; set; } = [];
}

public sealed class ChatMessageReceipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MessageId { get; set; }
    public Guid RecipientPeerId { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
    public DateTime? ReadAtUtc { get; set; }

    public ChatMessage? Message { get; set; }
}

public sealed class ChatAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MessageId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string MimeType { get; set; } = "application/octet-stream";
    public long FileSizeBytes { get; set; }
    public string Sha256 { get; set; } = string.Empty;
    public string LocalFilePath { get; set; } = string.Empty;
    public FileTransferStatus TransferStatus { get; set; } = FileTransferStatus.Pending;
    public long BytesTransferred { get; set; }

    public ChatMessage? Message { get; set; }
}

public sealed class ChatOutbox
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MessageId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid RecipientPeerId { get; set; }
    public MessageDeliveryStatus Status { get; set; } = MessageDeliveryStatus.Queued;
    public int Attempts { get; set; }
    public DateTime NextAttemptAtUtc { get; set; } = DateTime.UtcNow;
    public string? LastError { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ChatReaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MessageId { get; set; }
    public Guid PeerId { get; set; }
    public string Reaction { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ChatMessage? Message { get; set; }
}

public sealed class ChatPinnedMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Guid MessageId { get; set; }
    public Guid PinnedByPeerId { get; set; }
    public DateTime PinnedAtUtc { get; set; } = DateTime.UtcNow;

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
    string? AvatarBase64 = null,
    string? SigningPublicKeyBase64 = null,
    string? Fingerprint = null,
    ContactTrustStatus TrustStatus = ContactTrustStatus.Untrusted)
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
