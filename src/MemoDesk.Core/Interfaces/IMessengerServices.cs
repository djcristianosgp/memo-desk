using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Interfaces;

public interface IChatIdentityService
{
    Guid LocalPeerId { get; }
    string EcdhPublicKeyBase64 { get; }
    string EcdhPrivateKeyBase64 { get; }
    string EcdsaPublicKeyBase64 { get; }
    string EcdsaPrivateKeyBase64 { get; }
    string Fingerprint { get; }

    Task EnsureInitializedAsync(CancellationToken ct = default);
    byte[] SignPayload(byte[] data);
    bool VerifyPayload(string ecdsaPublicKeyBase64, byte[] data, string signatureBase64);
}

public interface IContactService
{
    Task<IReadOnlyList<ChatContact>> GetContactsAsync(CancellationToken ct = default);
    Task<ChatContact?> GetByPeerIdAsync(Guid peerId, CancellationToken ct = default);
    Task<ChatContact> UpsertDiscoveredContactAsync(DiscoveredPeer peer, CancellationToken ct = default);
    Task SetTrustStatusAsync(Guid peerId, ContactTrustStatus trustStatus, CancellationToken ct = default);
    Task SetCustomNameAsync(Guid peerId, string? customName, CancellationToken ct = default);
    Task RemoveContactAsync(Guid peerId, CancellationToken ct = default);
}

public interface IChatRepository
{
    Task<IReadOnlyList<ChatConversation>> GetConversationsAsync(CancellationToken ct = default);
    Task<ChatConversation> GetOrCreateDirectConversationAsync(Guid peerId, string peerName, string peerPublicKeyBase64, CancellationToken ct = default);
    Task<ChatConversation> CreateGroupConversationAsync(string title, string groupKeyBase64, IEnumerable<Guid> memberPeerIds, Guid? fixedId = null, ConversationType type = ConversationType.Group, string? department = null, CancellationToken ct = default);
    Task<ChatConversation?> GetConversationByIdAsync(Guid id, CancellationToken ct = default);
    Task UpdateConversationAsync(ChatConversation conversation, CancellationToken ct = default);

    Task<IReadOnlyList<ChatConversationMember>> GetMembersAsync(Guid conversationId, CancellationToken ct = default);
    Task AddOrReactivateMemberAsync(Guid conversationId, Guid peerId, string displayName, ConversationMemberRole role = ConversationMemberRole.Member, CancellationToken ct = default);
    Task RemoveMemberAsync(Guid conversationId, Guid peerId, CancellationToken ct = default);

    Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(Guid conversationId, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessage>> GetMessagesPagedAsync(Guid conversationId, int pageSize = 50, DateTime? beforeSentAtUtc = null, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessage>> SearchMessagesAsync(string query, Guid? conversationId = null, CancellationToken ct = default);
    Task<ChatMessage?> GetMessageByIdAsync(Guid messageId, CancellationToken ct = default);
    Task<ChatMessage> AddMessageAsync(ChatMessage message, CancellationToken ct = default);
    Task UpdateMessageContentAsync(Guid messageId, string newText, DateTime editedAtUtc, CancellationToken ct = default);
    Task SoftDeleteMessageAsync(Guid messageId, CancellationToken ct = default);

    Task MarkMessageDeliveredAsync(Guid messageId, DateTime receivedAtUtc, CancellationToken ct = default);
    Task UpsertReceiptAsync(Guid messageId, Guid recipientPeerId, DateTime? deliveredAtUtc, DateTime? readAtUtc, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessageReceipt>> GetReceiptsAsync(Guid messageId, CancellationToken ct = default);

    Task ToggleReactionAsync(Guid messageId, Guid peerId, string reaction, CancellationToken ct = default);
    Task PinMessageAsync(Guid conversationId, Guid messageId, Guid pinnedByPeerId, CancellationToken ct = default);
    Task UnpinMessageAsync(Guid conversationId, Guid messageId, CancellationToken ct = default);
    Task<IReadOnlyList<ChatPinnedMessage>> GetPinnedMessagesAsync(Guid conversationId, CancellationToken ct = default);

    Task EnqueueOutboxAsync(ChatOutbox entry, CancellationToken ct = default);
    Task<IReadOnlyList<ChatOutbox>> GetPendingOutboxAsync(DateTime nowUtc, int maxBatch = 25, CancellationToken ct = default);
    Task UpdateOutboxEntryAsync(ChatOutbox entry, CancellationToken ct = default);

    Task<ChatAttachment> AddAttachmentAsync(ChatAttachment attachment, CancellationToken ct = default);
    Task UpdateAttachmentAsync(ChatAttachment attachment, CancellationToken ct = default);

    Task MarkConversationReadAsync(Guid conversationId, CancellationToken ct = default);
    Task<int> GetTotalUnreadCountAsync(CancellationToken ct = default);
    Task<NoteShareGrant> UpsertNoteShareGrantAsync(Guid noteId, Guid conversationId, Guid? recipientPeerId, ShareAccessMode accessMode, CancellationToken ct = default);
    Task<NoteShareGrant?> GetNoteShareGrantAsync(Guid noteId, Guid conversationId, Guid senderPeerId, CancellationToken ct = default);
    Task RevokeNoteShareGrantAsync(Guid noteId, Guid conversationId, CancellationToken ct = default);
    Task MarkMessageShareRevokedAsync(Guid messageId, CancellationToken ct = default);
    Task MarkNoteSharesRevokedByNoteAsync(Guid noteId, Guid conversationId, CancellationToken ct = default);
}

public interface ICollaborationService
{
    Task<MemoItem> CreateTaskFromMessageAsync(
        ChatMessage sourceMessage,
        string title,
        string description,
        TaskPriority priority,
        DateTime? dueDateUtc,
        IEnumerable<string>? checklistItems = null,
        CancellationToken ct = default);
}

public interface IP2pMessengerService : IAsyncDisposable
{
    Guid LocalPeerId { get; }
    string LocalPublicKeyBase64 { get; }
    string LocalSigningPublicKeyBase64 { get; }
    string LocalFingerprint { get; }
    int ListeningPort { get; }
    bool IsRunning { get; }
    UserPresenceStatus CurrentPresence { get; }

    event EventHandler? PeersUpdated;
    event EventHandler<ChatMessage>? MessageReceived;
    event EventHandler<ChatConversation>? ConversationUpdated;
    event EventHandler<Guid>? NoteShareRevoked;
    event EventHandler<ChatContact>? ContactKeyChanged;
    event EventHandler<(Guid ConversationId, Guid PeerId, string UserName)>? TypingReceived;

    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
    void SetPresence(UserPresenceStatus status);
    IReadOnlyList<DiscoveredPeer> GetOnlinePeers();
    IReadOnlyList<DiscoveredPeer> GetAllKnownPeers();
    Task<bool> TryConnectManualPeerAsync(string ipAddress, int port, CancellationToken ct = default);

    Task<ChatMessage> SendTextMessageAsync(Guid conversationId, string text, Guid? replyToMessageId = null, CancellationToken ct = default);
    Task<ChatMessage> SendFileMessageAsync(Guid conversationId, string filePath, IProgress<double>? progress = null, CancellationToken ct = default);
    Task<ChatMessage> SendNoteShareMessageAsync(Guid conversationId, MemoItem note, ShareAccessMode accessMode = ShareAccessMode.ReadOnly, CancellationToken ct = default);
    Task<ChatMessage> SendChecklistShareMessageAsync(Guid conversationId, MemoItem checklist, ShareAccessMode accessMode = ShareAccessMode.ReadOnly, CancellationToken ct = default);
    Task<ChatMessage> SendTaskShareMessageAsync(Guid conversationId, MemoItem task, string? assigneeName = null, CancellationToken ct = default);
    Task RevokeNoteShareAsync(ChatMessage message, CancellationToken ct = default);
    Task<bool> SendSharedNoteEditAsync(ChatMessage shareMessage, string newTitle, string newContent, CancellationToken ct = default);
    Task<ChatConversation> CreateGroupAsync(string title, IReadOnlyList<DiscoveredPeer> members, ConversationType type = ConversationType.Group, string? department = null, CancellationToken ct = default);
    Task RotateGroupKeyAndRemoveMemberAsync(Guid conversationId, Guid memberPeerId, CancellationToken ct = default);
    Task<int> ProcessOutboxOnceAsync(CancellationToken ct = default);
    Task SendTypingAsync(Guid conversationId, CancellationToken ct = default);
}
