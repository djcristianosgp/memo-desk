using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MemoDesk.Infrastructure.Repositories;

public sealed class ChatRepository(IDbContextFactory<MemoDeskDbContext> dbFactory) : IChatRepository
{
    private static readonly SemaphoreSlim WriteGate = new(1, 1);

    public async Task<IReadOnlyList<ChatConversation>> GetConversationsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatConversations
            .AsNoTracking()
            .Where(c => !c.IsArchived)
            .OrderByDescending(c => c.IsPinned)
            .ThenByDescending(c => c.UnreadCount > 0)
            .ThenByDescending(c => c.LastMessageAtUtc)
            .ToListAsync(ct);
    }

    public async Task<ChatConversation> GetOrCreateDirectConversationAsync(
        Guid peerId,
        string peerName,
        string peerPublicKeyBase64,
        CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var existing = await db.ChatConversations
                .FirstOrDefaultAsync(c => !c.IsGroup && c.Type == ConversationType.Direct && c.PeerId == peerId, ct);

            if (existing is not null)
            {
                if (existing.Title != peerName || existing.PeerPublicKeyBase64 != peerPublicKeyBase64)
                {
                    existing.Title = peerName;
                    existing.PeerPublicKeyBase64 = peerPublicKeyBase64;
                    await db.SaveChangesAsync(ct);
                }
                return existing;
            }

            var created = new ChatConversation
            {
                Id = Guid.NewGuid(),
                Title = peerName,
                IsGroup = false,
                Type = ConversationType.Direct,
                PeerId = peerId,
                PeerPublicKeyBase64 = peerPublicKeyBase64,
                MemberPeerIdsCsv = peerId.ToString(),
                CreatedAtUtc = DateTime.UtcNow,
                LastMessageAtUtc = DateTime.UtcNow
            };
            db.ChatConversations.Add(created);
            await db.SaveChangesAsync(ct);
            return created;
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<ChatConversation> CreateGroupConversationAsync(
        string title,
        string groupKeyBase64,
        IEnumerable<Guid> memberPeerIds,
        Guid? fixedId = null,
        ConversationType type = ConversationType.Group,
        string? department = null,
        CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            if (fixedId.HasValue)
            {
                var existing = await db.ChatConversations
                    .Include(c => c.Members)
                    .FirstOrDefaultAsync(c => c.Id == fixedId.Value, ct);
                if (existing is not null) return existing;
            }

            var distinctMembers = memberPeerIds.Distinct().ToList();
            var created = new ChatConversation
            {
                Id = fixedId ?? Guid.NewGuid(),
                Title = title,
                IsGroup = true,
                Type = type,
                Department = department,
                GroupKeyBase64 = groupKeyBase64,
                KeyVersion = 1,
                MemberPeerIdsCsv = string.Join(",", distinctMembers),
                CreatedAtUtc = DateTime.UtcNow,
                LastMessageAtUtc = DateTime.UtcNow
            };
            db.ChatConversations.Add(created);

            foreach (var mid in distinctMembers)
            {
                db.ChatConversationMembers.Add(new ChatConversationMember
                {
                    ConversationId = created.Id,
                    PeerId = mid,
                    DisplayName = mid.ToString()[..8],
                    Role = ConversationMemberRole.Member,
                    IsActive = true
                });
            }

            await db.SaveChangesAsync(ct);
            return created;
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<ChatConversation?> GetConversationByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatConversations
            .AsNoTracking()
            .Include(c => c.Members.Where(m => m.IsActive))
            .FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task UpdateConversationAsync(ChatConversation conversation, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var existing = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversation.Id, ct);
            if (existing is null) return;

            existing.Title = conversation.Title;
            existing.GroupKeyBase64 = conversation.GroupKeyBase64;
            existing.KeyVersion = conversation.KeyVersion;
            existing.MemberPeerIdsCsv = conversation.MemberPeerIdsCsv;
            existing.IsArchived = conversation.IsArchived;
            existing.IsMuted = conversation.IsMuted;
            existing.IsPinned = conversation.IsPinned;
            existing.IsFavorite = conversation.IsFavorite;
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<IReadOnlyList<ChatConversationMember>> GetMembersAsync(Guid conversationId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatConversationMembers
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.IsActive)
            .ToListAsync(ct);
    }

    public async Task AddOrReactivateMemberAsync(
        Guid conversationId,
        Guid peerId,
        string displayName,
        ConversationMemberRole role = ConversationMemberRole.Member,
        CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var existing = await db.ChatConversationMembers
                .FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.PeerId == peerId, ct);
            if (existing is null)
            {
                db.ChatConversationMembers.Add(new ChatConversationMember
                {
                    ConversationId = conversationId,
                    PeerId = peerId,
                    DisplayName = displayName,
                    Role = role,
                    IsActive = true
                });
            }
            else
            {
                existing.IsActive = true;
                existing.LeftAtUtc = null;
                existing.DisplayName = displayName;
                existing.Role = role;
            }
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task RemoveMemberAsync(Guid conversationId, Guid peerId, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var member = await db.ChatConversationMembers
                .FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.PeerId == peerId, ct);
            if (member is not null)
            {
                member.IsActive = false;
                member.LeftAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(Guid conversationId, CancellationToken ct = default) =>
        await GetMessagesPagedAsync(conversationId, pageSize: 200, beforeSentAtUtc: null, ct);

    public async Task<IReadOnlyList<ChatMessage>> GetMessagesPagedAsync(
        Guid conversationId,
        int pageSize = 50,
        DateTime? beforeSentAtUtc = null,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var query = db.ChatMessages
            .AsNoTracking()
            .Include(m => m.Reactions)
            .Include(m => m.Receipts)
            .Include(m => m.Attachments)
            .Where(m => m.ConversationId == conversationId && m.DeletedAtUtc == null);

        if (beforeSentAtUtc.HasValue)
            query = query.Where(m => m.SentAtUtc < beforeSentAtUtc.Value);

        var desc = await query
            .OrderByDescending(m => m.SentAtUtc)
            .Take(pageSize)
            .ToListAsync(ct);

        desc.Reverse();
        return desc;
    }

    public async Task<IReadOnlyList<ChatMessage>> SearchMessagesAsync(
        string queryText,
        Guid? conversationId = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(queryText)) return [];
        var term = queryText.Trim().ToLowerInvariant();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var q = db.ChatMessages
            .AsNoTracking()
            .Where(m => m.DeletedAtUtc == null && m.TextContent.ToLower().Contains(term));
        if (conversationId.HasValue)
            q = q.Where(m => m.ConversationId == conversationId.Value);
        return await q.OrderByDescending(m => m.SentAtUtc).Take(50).ToListAsync(ct);
    }

    public async Task<ChatMessage?> GetMessageByIdAsync(Guid messageId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatMessages
            .AsNoTracking()
            .Include(m => m.Reactions)
            .Include(m => m.Receipts)
            .Include(m => m.Attachments)
            .FirstOrDefaultAsync(m => m.Id == messageId, ct);
    }

    public async Task<ChatMessage> AddMessageAsync(ChatMessage message, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var exists = await db.ChatMessages.AnyAsync(m => m.Id == message.Id, ct);
            if (exists) return message;

            db.ChatMessages.Add(message);

            var conv = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == message.ConversationId, ct);
            if (conv is not null)
            {
                conv.LastMessageAtUtc = message.SentAtUtc;
                if (!message.IsOutgoing)
                    conv.UnreadCount++;
            }

            await db.SaveChangesAsync(ct);
            return message;
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task UpdateMessageContentAsync(Guid messageId, string newText, DateTime editedAtUtc, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var msg = await db.ChatMessages.FirstOrDefaultAsync(m => m.Id == messageId, ct);
            if (msg is not null)
            {
                msg.TextContent = newText;
                msg.EditedAtUtc = editedAtUtc;
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task SoftDeleteMessageAsync(Guid messageId, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var msg = await db.ChatMessages.FirstOrDefaultAsync(m => m.Id == messageId, ct);
            if (msg is not null)
            {
                msg.DeletedAtUtc = DateTime.UtcNow;
                msg.TextContent = "[Mensagem excluída]";
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task MarkMessageDeliveredAsync(Guid messageId, DateTime receivedAtUtc, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var msg = await db.ChatMessages.FirstOrDefaultAsync(m => m.Id == messageId, ct);
            if (msg is not null)
            {
                msg.ReceivedAtUtc ??= receivedAtUtc;
                if (msg.Status != MessageDeliveryStatus.Read)
                    msg.Status = MessageDeliveryStatus.Delivered;
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task UpsertReceiptAsync(
        Guid messageId,
        Guid recipientPeerId,
        DateTime? deliveredAtUtc,
        DateTime? readAtUtc,
        CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var receipt = await db.ChatMessageReceipts
                .FirstOrDefaultAsync(r => r.MessageId == messageId && r.RecipientPeerId == recipientPeerId, ct);

            if (receipt is null)
            {
                db.ChatMessageReceipts.Add(new ChatMessageReceipt
                {
                    MessageId = messageId,
                    RecipientPeerId = recipientPeerId,
                    DeliveredAtUtc = deliveredAtUtc,
                    ReadAtUtc = readAtUtc
                });
            }
            else
            {
                if (deliveredAtUtc.HasValue) receipt.DeliveredAtUtc ??= deliveredAtUtc;
                if (readAtUtc.HasValue) receipt.ReadAtUtc ??= readAtUtc;
            }
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<IReadOnlyList<ChatMessageReceipt>> GetReceiptsAsync(Guid messageId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatMessageReceipts.AsNoTracking().Where(r => r.MessageId == messageId).ToListAsync(ct);
    }

    public async Task ToggleReactionAsync(Guid messageId, Guid peerId, string reaction, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var existing = await db.ChatReactions
                .FirstOrDefaultAsync(r => r.MessageId == messageId && r.PeerId == peerId && r.Reaction == reaction, ct);
            if (existing is not null)
                db.ChatReactions.Remove(existing);
            else
                db.ChatReactions.Add(new ChatReaction { MessageId = messageId, PeerId = peerId, Reaction = reaction });

            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task PinMessageAsync(Guid conversationId, Guid messageId, Guid pinnedByPeerId, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var exists = await db.ChatPinnedMessages.AnyAsync(p => p.ConversationId == conversationId && p.MessageId == messageId, ct);
            if (!exists)
            {
                db.ChatPinnedMessages.Add(new ChatPinnedMessage
                {
                    ConversationId = conversationId,
                    MessageId = messageId,
                    PinnedByPeerId = pinnedByPeerId
                });
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task UnpinMessageAsync(Guid conversationId, Guid messageId, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var pin = await db.ChatPinnedMessages.FirstOrDefaultAsync(p => p.ConversationId == conversationId && p.MessageId == messageId, ct);
            if (pin is not null)
            {
                db.ChatPinnedMessages.Remove(pin);
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<IReadOnlyList<ChatPinnedMessage>> GetPinnedMessagesAsync(Guid conversationId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatPinnedMessages
            .AsNoTracking()
            .Where(p => p.ConversationId == conversationId)
            .OrderByDescending(p => p.PinnedAtUtc)
            .ToListAsync(ct);
    }

    public async Task EnqueueOutboxAsync(ChatOutbox entry, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            db.ChatOutboxEntries.Add(entry);
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<IReadOnlyList<ChatOutbox>> GetPendingOutboxAsync(DateTime nowUtc, int maxBatch = 25, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatOutboxEntries
            .AsNoTracking()
            .Where(o => (o.Status == MessageDeliveryStatus.Queued || o.Status == MessageDeliveryStatus.Sending)
                        && o.NextAttemptAtUtc <= nowUtc)
            .OrderBy(o => o.CreatedAtUtc)
            .Take(maxBatch)
            .ToListAsync(ct);
    }

    public async Task UpdateOutboxEntryAsync(ChatOutbox entry, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var existing = await db.ChatOutboxEntries.FirstOrDefaultAsync(o => o.Id == entry.Id, ct);
            if (existing is not null)
            {
                existing.Status = entry.Status;
                existing.Attempts = entry.Attempts;
                existing.NextAttemptAtUtc = entry.NextAttemptAtUtc;
                existing.LastError = entry.LastError;
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<ChatAttachment> AddAttachmentAsync(ChatAttachment attachment, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            db.ChatAttachments.Add(attachment);
            await db.SaveChangesAsync(ct);
            return attachment;
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task UpdateAttachmentAsync(ChatAttachment attachment, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            db.ChatAttachments.Update(attachment);
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task MarkConversationReadAsync(Guid conversationId, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var conv = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId, ct);
            if (conv is not null && conv.UnreadCount > 0)
            {
                conv.UnreadCount = 0;
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<int> GetTotalUnreadCountAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatConversations.AsNoTracking().SumAsync(c => c.UnreadCount, ct);
    }

    public async Task<NoteShareGrant> UpsertNoteShareGrantAsync(
        Guid noteId,
        Guid conversationId,
        Guid? recipientPeerId,
        ShareAccessMode accessMode,
        CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var existing = await db.NoteShareGrants.FirstOrDefaultAsync(g =>
                g.NoteId == noteId && g.ConversationId == conversationId, ct);

            if (existing is not null)
            {
                existing.AccessMode = accessMode;
                existing.IsRevoked = false;
                existing.RevokedAtUtc = null;
                await db.SaveChangesAsync(ct);
                return existing;
            }

            var created = new NoteShareGrant
            {
                NoteId = noteId,
                ConversationId = conversationId,
                RecipientPeerId = recipientPeerId,
                AccessMode = accessMode,
                IsRevoked = false
            };
            db.NoteShareGrants.Add(created);
            await db.SaveChangesAsync(ct);
            return created;
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<NoteShareGrant?> GetNoteShareGrantAsync(
        Guid noteId,
        Guid conversationId,
        Guid senderPeerId,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.NoteShareGrants.AsNoTracking().FirstOrDefaultAsync(g =>
            g.NoteId == noteId &&
            (g.RecipientPeerId == senderPeerId || (g.RecipientPeerId == null && g.ConversationId == conversationId)), ct);
    }

    public async Task RevokeNoteShareGrantAsync(Guid noteId, Guid conversationId, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var grants = await db.NoteShareGrants
                .Where(g => g.NoteId == noteId && g.ConversationId == conversationId && !g.IsRevoked)
                .ToListAsync(ct);
            foreach (var g in grants)
            {
                g.IsRevoked = true;
                g.RevokedAtUtc = DateTime.UtcNow;
            }
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task MarkMessageShareRevokedAsync(Guid messageId, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var msg = await db.ChatMessages.FirstOrDefaultAsync(m => m.Id == messageId, ct);
            if (msg is not null)
            {
                msg.IsShareRevoked = true;
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task MarkNoteSharesRevokedByNoteAsync(Guid noteId, Guid conversationId, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var msgs = await db.ChatMessages
                .Where(m => m.ConversationId == conversationId && m.SharedNoteId == noteId)
                .ToListAsync(ct);
            foreach (var m in msgs)
                m.IsShareRevoked = true;
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }
}
