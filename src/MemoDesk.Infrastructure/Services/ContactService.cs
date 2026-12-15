using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Security;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MemoDesk.Infrastructure.Services;

public sealed class ContactService(IDbContextFactory<MemoDeskDbContext> dbFactory) : IContactService
{
    public async Task<IReadOnlyList<ChatContact>> GetContactsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatContacts.AsNoTracking().OrderBy(c => c.CustomName ?? c.DisplayName).ToListAsync(ct);
    }

    public async Task<ChatContact?> GetByPeerIdAsync(Guid peerId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ChatContacts.AsNoTracking().FirstOrDefaultAsync(c => c.PeerId == peerId, ct);
    }

    public async Task<ChatContact> UpsertDiscoveredContactAsync(DiscoveredPeer peer, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var existing = await db.ChatContacts.FirstOrDefaultAsync(c => c.PeerId == peer.PeerId, ct);
        var fp = peer.Fingerprint ?? E2eeCrypto.ComputeFingerprint(peer.PublicKeyBase64, peer.SigningPublicKeyBase64);

        if (existing is null)
        {
            var created = new ChatContact
            {
                PeerId = peer.PeerId,
                DisplayName = peer.UserName,
                AvatarBase64 = peer.AvatarBase64,
                PublicKeyBase64 = peer.PublicKeyBase64,
                SigningPublicKeyBase64 = peer.SigningPublicKeyBase64 ?? string.Empty,
                Fingerprint = fp,
                TrustStatus = ContactTrustStatus.Untrusted,
                LastIpAddress = peer.IpAddress,
                LastPort = peer.MessengerPort,
                LastSeenAtUtc = peer.LastSeenUtc
            };
            db.ChatContacts.Add(created);
            await db.SaveChangesAsync(ct);
            return created;
        }

        // Detect public key change on a previously trusted contact
        if (!string.IsNullOrWhiteSpace(existing.PublicKeyBase64) &&
            !string.IsNullOrWhiteSpace(peer.PublicKeyBase64) &&
            existing.PublicKeyBase64 != peer.PublicKeyBase64)
        {
            existing.TrustStatus = ContactTrustStatus.KeyChanged;
            existing.PublicKeyBase64 = peer.PublicKeyBase64;
            existing.SigningPublicKeyBase64 = peer.SigningPublicKeyBase64 ?? existing.SigningPublicKeyBase64;
            existing.Fingerprint = fp;
        }
        else if (string.IsNullOrWhiteSpace(existing.SigningPublicKeyBase64) && !string.IsNullOrWhiteSpace(peer.SigningPublicKeyBase64))
        {
            existing.SigningPublicKeyBase64 = peer.SigningPublicKeyBase64;
            existing.Fingerprint = fp;
        }

        existing.DisplayName = peer.UserName;
        if (peer.AvatarBase64 is not null) existing.AvatarBase64 = peer.AvatarBase64;
        if (!string.IsNullOrWhiteSpace(peer.IpAddress)) existing.LastIpAddress = peer.IpAddress;
        if (peer.MessengerPort > 0) existing.LastPort = peer.MessengerPort;
        if (peer.LastSeenUtc > existing.LastSeenAtUtc) existing.LastSeenAtUtc = peer.LastSeenUtc;

        await db.SaveChangesAsync(ct);
        return existing;
    }

    public async Task SetTrustStatusAsync(Guid peerId, ContactTrustStatus trustStatus, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await db.ChatContacts.FirstOrDefaultAsync(x => x.PeerId == peerId, ct);
        if (c is not null)
        {
            c.TrustStatus = trustStatus;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task SetCustomNameAsync(Guid peerId, string? customName, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await db.ChatContacts.FirstOrDefaultAsync(x => x.PeerId == peerId, ct);
        if (c is not null)
        {
            c.CustomName = string.IsNullOrWhiteSpace(customName) ? null : customName.Trim();
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task RemoveContactAsync(Guid peerId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await db.ChatContacts.FirstOrDefaultAsync(x => x.PeerId == peerId, ct);
        if (c is not null)
        {
            db.ChatContacts.Remove(c);
            await db.SaveChangesAsync(ct);
        }
    }
}
