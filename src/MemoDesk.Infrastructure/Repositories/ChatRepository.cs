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
            .OrderByDescending(c => c.UnreadCount > 0)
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
                .FirstOrDefaultAsync(c => !c.IsGroup && c.PeerId == peerId, ct);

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
                PeerId = peerId,
                PeerPublicKeyBase64 = peerPublicKeyBase64,
                MemberPeerIdsCsv = peerId.ToString(),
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
        CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            if (fixedId.HasValue)
            {
                var existing = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == fixedId.Value, ct);
                if (existing is not null) return existing;
            }

            var created = new ChatConversation
            {
                Id = fixedId ?? Guid.NewGuid(),
                Title = title,
                IsGroup = true,
                GroupKeyBase64 = groupKeyBase64,
                MemberPeerIdsCsv = string.Join(",", memberPeerIds.Distinct()),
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

    public async Task<ChatConversation?> GetConversationByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatConversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(Guid conversationId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.SentAtUtc)
            .ToListAsync(ct);
    }

    public async Task<ChatMessage> AddMessageAsync(ChatMessage message, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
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

    public async Task MarkMessageDeliveredAsync(Guid messageId, DateTime receivedAtUtc, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var msg = await db.ChatMessages.FirstOrDefaultAsync(m => m.Id == messageId, ct);
            if (msg is not null)
            {
                msg.ReceivedAtUtc = receivedAtUtc;
                msg.Status = MessageDeliveryStatus.Delivered;
                await db.SaveChangesAsync(ct);
            }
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
