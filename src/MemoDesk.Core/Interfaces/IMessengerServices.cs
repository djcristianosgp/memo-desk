using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Interfaces;

public interface IChatRepository
{
    Task<IReadOnlyList<ChatConversation>> GetConversationsAsync(CancellationToken ct = default);
    Task<ChatConversation> GetOrCreateDirectConversationAsync(Guid peerId, string peerName, string peerPublicKeyBase64, CancellationToken ct = default);
    Task<ChatConversation> CreateGroupConversationAsync(string title, string groupKeyBase64, IEnumerable<Guid> memberPeerIds, Guid? fixedId = null, CancellationToken ct = default);
    Task<ChatConversation?> GetConversationByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(Guid conversationId, CancellationToken ct = default);
    Task<ChatMessage> AddMessageAsync(ChatMessage message, CancellationToken ct = default);
    Task MarkMessageDeliveredAsync(Guid messageId, DateTime receivedAtUtc, CancellationToken ct = default);
    Task MarkConversationReadAsync(Guid conversationId, CancellationToken ct = default);
    Task<int> GetTotalUnreadCountAsync(CancellationToken ct = default);
}

public interface IP2pMessengerService : IAsyncDisposable
{
    Guid LocalPeerId { get; }
    string LocalPublicKeyBase64 { get; }
    int ListeningPort { get; }
    bool IsRunning { get; }

    event EventHandler? PeersUpdated;
    event EventHandler<ChatMessage>? MessageReceived;
    event EventHandler<ChatConversation>? ConversationUpdated;

    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
    IReadOnlyList<DiscoveredPeer> GetOnlinePeers();
    Task<bool> TryConnectManualPeerAsync(string ipAddress, int port, CancellationToken ct = default);

    Task<ChatMessage> SendTextMessageAsync(Guid conversationId, string text, CancellationToken ct = default);
    Task<ChatMessage> SendFileMessageAsync(Guid conversationId, string filePath, CancellationToken ct = default);
    Task<ChatMessage> SendNoteShareMessageAsync(Guid conversationId, MemoItem note, CancellationToken ct = default);
    Task<ChatConversation> CreateGroupAsync(string title, IReadOnlyList<DiscoveredPeer> members, CancellationToken ct = default);
}
