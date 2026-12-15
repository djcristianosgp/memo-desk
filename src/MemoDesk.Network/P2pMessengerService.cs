using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace MemoDesk.Network;

public sealed class P2pMessengerService(
    IChatRepository chatRepo,
    IMemoRepository memoRepo,
    INoteSyncBus syncBus,
    ISettingsService settingsService,
    IAppPaths paths,
    ILogger<P2pMessengerService> logger) : IP2pMessengerService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<Guid, DiscoveredPeer> _peers = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private WebApplication? _server;
    private CancellationTokenSource? _cts;
    private string _privateKeyBase64 = string.Empty;
    private string _localIp = "127.0.0.1";

    public Guid LocalPeerId { get; private set; }
    public string LocalPublicKeyBase64 { get; private set; } = string.Empty;
    public int ListeningPort { get; private set; }
    public bool IsRunning => _server is not null;
    public UserPresenceStatus CurrentPresence { get; private set; } = UserPresenceStatus.Online;

    public event EventHandler? PeersUpdated;
    public event EventHandler<ChatMessage>? MessageReceived;
    public event EventHandler<ChatConversation>? ConversationUpdated;
    public event EventHandler<Guid>? NoteShareRevoked;

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (_server is not null) return;

        await EnsureIdentityAsync(ct);
        await SeedKnownPeersFromHistoryAsync(ct);
        _localIp = ResolveLocalIpAddress();
        ListeningPort = FindAvailablePort(settingsService.Current.MessengerPort);
        _cts = new CancellationTokenSource();

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls($"http://0.0.0.0:{ListeningPort}");
        var app = builder.Build();

        app.Use(async (ctx, next) =>
        {
            var remoteIp = ctx.Connection.RemoteIpAddress;
            if (remoteIp is not null && !IsLocalOrPrivateNetwork(remoteIp))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next();
        });

        app.MapGet("/p2p/ping", () => Results.Ok(new PeerBeaconDto(
            LocalPeerId,
            settingsService.Current.UserName,
            ListeningPort,
            LocalPublicKeyBase64,
            CurrentPresence)));

        app.MapGet("/p2p/avatar", () => Results.Ok(new AvatarDto(settingsService.Current.UserAvatarBase64)));

        app.MapPost("/p2p/message", (Delegate)HandleIncomingMessageAsync);
        app.MapPost("/p2p/group-invite", (Delegate)HandleIncomingGroupInviteAsync);
        app.MapPost("/p2p/note-revoke", (Delegate)HandleIncomingNoteRevokeAsync);
        app.MapPost("/p2p/note-edit", (Delegate)HandleIncomingNoteEditAsync);

        await app.StartAsync(ct);
        _server = app;

        _ = RunUdpDiscoveryAsync(_cts.Token);
        logger.LogInformation("P2P Messenger iniciado em {Ip}:{Port} (PeerId: {PeerId})", _localIp, ListeningPort, LocalPeerId);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        _cts?.Cancel();
        if (_server is not null)
        {
            await _server.StopAsync(ct);
            await _server.DisposeAsync();
            _server = null;
        }
        _peers.Clear();
    }

    public void SetPresence(UserPresenceStatus status)
    {
        if (status == UserPresenceStatus.Offline) return;
        CurrentPresence = status;
    }

    public IReadOnlyList<DiscoveredPeer> GetOnlinePeers()
    {
        var cutoff = DateTime.UtcNow.AddSeconds(-25);
        return _peers.Values
            .Where(p => p.LastSeenUtc >= cutoff)
            .OrderBy(p => p.UserName)
            .ToList();
    }

    public IReadOnlyList<DiscoveredPeer> GetAllKnownPeers()
    {
        var cutoff = DateTime.UtcNow.AddSeconds(-25);
        return _peers.Values
            .Select(p => p.LastSeenUtc >= cutoff ? p : p with { Status = UserPresenceStatus.Offline })
            .OrderBy(p => p.Status == UserPresenceStatus.Offline ? 1 : 0)
            .ThenBy(p => p.UserName)
            .ToList();
    }

    public async Task<bool> TryConnectManualPeerAsync(string ipAddress, int port, CancellationToken ct = default)
    {
        try
        {
            var json = await _http.GetStringAsync($"http://{ipAddress}:{port}/p2p/ping", ct);
            var beacon = JsonSerializer.Deserialize<PeerBeaconDto>(json, JsonOpts);
            if (beacon is null || beacon.PeerId == LocalPeerId) return false;

            var existingAvatar = _peers.TryGetValue(beacon.PeerId, out var prev) ? prev.AvatarBase64 : null;
            var peer = new DiscoveredPeer(
                beacon.PeerId,
                beacon.UserName,
                ipAddress,
                beacon.MessengerPort,
                beacon.PublicKeyBase64,
                DateTime.UtcNow,
                beacon.Status,
                existingAvatar);
            _peers[peer.PeerId] = peer;
            PeersUpdated?.Invoke(this, EventArgs.Empty);
            _ = FetchPeerAvatarAsync(peer);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao conectar manualmente em {Ip}:{Port}", ipAddress, port);
            return false;
        }
    }

    public async Task<ChatMessage> SendTextMessageAsync(Guid conversationId, string text, CancellationToken ct = default)
    {
        var conv = await chatRepo.GetConversationByIdAsync(conversationId, ct)
            ?? throw new InvalidOperationException("Conversa não encontrada.");

        var msg = new ChatMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            SenderPeerId = LocalPeerId,
            SenderName = settingsService.Current.UserName,
            IsOutgoing = true,
            Kind = ChatMessageKind.Text,
            TextContent = text,
            SentAtUtc = DateTime.UtcNow,
            Status = MessageDeliveryStatus.Sending
        };

        await chatRepo.AddMessageAsync(msg, ct);
        await DispatchEncryptedMessageAsync(conv, msg, new DecryptedPayloadDto(
            msg.Id, msg.ConversationId, conv.IsGroup, LocalPeerId, msg.SenderName,
            ChatMessageKind.Text, text, null, null, null, null, null, ShareAccessMode.ReadOnly, msg.SentAtUtc), ct);

        return msg;
    }

    public async Task<ChatMessage> SendFileMessageAsync(Guid conversationId, string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Arquivo não encontrado.", filePath);

        var conv = await chatRepo.GetConversationByIdAsync(conversationId, ct)
            ?? throw new InvalidOperationException("Conversa não encontrada.");

        var bytes = await File.ReadAllBytesAsync(filePath, ct);
        var fileName = Path.GetFileName(filePath);

        var msg = new ChatMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            SenderPeerId = LocalPeerId,
            SenderName = settingsService.Current.UserName,
            IsOutgoing = true,
            Kind = ChatMessageKind.File,
            TextContent = $"Arquivo enviado: {fileName}",
            FileName = fileName,
            FileSizeBytes = bytes.LongLength,
            LocalFilePath = filePath,
            SentAtUtc = DateTime.UtcNow,
            Status = MessageDeliveryStatus.Sending
        };

        await chatRepo.AddMessageAsync(msg, ct);
        await DispatchEncryptedMessageAsync(conv, msg, new DecryptedPayloadDto(
            msg.Id, msg.ConversationId, conv.IsGroup, LocalPeerId, msg.SenderName,
            ChatMessageKind.File, msg.TextContent, fileName, Convert.ToBase64String(bytes),
            null, null, null, ShareAccessMode.ReadOnly, msg.SentAtUtc), ct);

        return msg;
    }

    public async Task<ChatMessage> SendNoteShareMessageAsync(
        Guid conversationId,
        MemoItem note,
        ShareAccessMode accessMode = ShareAccessMode.ReadOnly,
        CancellationToken ct = default)
    {
        var conv = await chatRepo.GetConversationByIdAsync(conversationId, ct)
            ?? throw new InvalidOperationException("Conversa não encontrada.");

        await chatRepo.UpsertNoteShareGrantAsync(note.Id, conv.Id, conv.PeerId, accessMode, ct);

        var modeLabel = accessMode == ShareAccessMode.ReadWrite ? "Leitura e escrita" : "Somente leitura";
        var msg = new ChatMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            SenderPeerId = LocalPeerId,
            SenderName = settingsService.Current.UserName,
            IsOutgoing = true,
            Kind = ChatMessageKind.NoteShare,
            TextContent = $"Nota compartilhada ({modeLabel}): {note.Title}",
            SharedNoteId = note.Id,
            SharedNoteTitle = note.Title,
            SharedNoteContent = note.PlainTextContent,
            SharedNoteMode = accessMode,
            SentAtUtc = DateTime.UtcNow,
            Status = MessageDeliveryStatus.Sending
        };

        await chatRepo.AddMessageAsync(msg, ct);
        await DispatchEncryptedMessageAsync(conv, msg, new DecryptedPayloadDto(
            msg.Id, msg.ConversationId, conv.IsGroup, LocalPeerId, msg.SenderName,
            ChatMessageKind.NoteShare, msg.TextContent, null, null,
            note.Id, note.Title, note.PlainTextContent, accessMode, msg.SentAtUtc), ct);

        return msg;
    }

    public async Task RevokeNoteShareAsync(ChatMessage message, CancellationToken ct = default)
    {
        if (message.SharedNoteId is null) return;
        var conv = await chatRepo.GetConversationByIdAsync(message.ConversationId, ct);
        if (conv is null) return;

        await chatRepo.RevokeNoteShareGrantAsync(message.SharedNoteId.Value, conv.Id, ct);
        await chatRepo.MarkMessageShareRevokedAsync(message.Id, ct);
        message.IsShareRevoked = true;

        var revokePayload = JsonSerializer.Serialize(new NoteRevokeDto(message.Id, message.SharedNoteId.Value, conv.Id));
        foreach (var peer in ResolveTargetPeers(conv))
        {
            try
            {
                var env = EncryptForConversationOrPeer(conv, peer, revokePayload);
                await _http.PostAsync(
                    $"http://{peer.IpAddress}:{peer.MessengerPort}/p2p/note-revoke",
                    new StringContent(JsonSerializer.Serialize(env), Encoding.UTF8, "application/json"),
                    ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha ao notificar revogação para {Peer}", peer.UserName);
            }
        }
        NoteShareRevoked?.Invoke(this, message.Id);
    }

    public async Task<bool> SendSharedNoteEditAsync(
        ChatMessage shareMessage,
        string newTitle,
        string newContent,
        CancellationToken ct = default)
    {
        if (shareMessage.IsShareRevoked ||
            shareMessage.SharedNoteId is null ||
            shareMessage.SharedNoteMode != ShareAccessMode.ReadWrite)
            return false;

        if (!_peers.TryGetValue(shareMessage.SenderPeerId, out var ownerPeer))
            return false;

        var conv = await chatRepo.GetConversationByIdAsync(shareMessage.ConversationId, ct);
        if (conv is null) return false;

        var editPayload = JsonSerializer.Serialize(new NoteEditDto(
            shareMessage.SharedNoteId.Value,
            conv.Id,
            newTitle,
            newContent));

        var aesKey = E2eeCrypto.DeriveSharedAesKey(_privateKeyBase64, ownerPeer.PublicKeyBase64);
        var (cipher, nonce, tag) = E2eeCrypto.EncryptText(aesKey, editPayload);
        var env = new P2pEncryptedEnvelope(conv.Id, false, LocalPeerId, LocalPublicKeyBase64, cipher, nonce, tag);

        var resp = await _http.PostAsync(
            $"http://{ownerPeer.IpAddress}:{ownerPeer.MessengerPort}/p2p/note-edit",
            new StringContent(JsonSerializer.Serialize(env), Encoding.UTF8, "application/json"),
            ct);

        if (resp.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            await chatRepo.MarkMessageShareRevokedAsync(shareMessage.Id, ct);
            shareMessage.IsShareRevoked = true;
            NoteShareRevoked?.Invoke(this, shareMessage.Id);
            return false;
        }

        return resp.IsSuccessStatusCode;
    }

    private List<DiscoveredPeer> ResolveTargetPeers(ChatConversation conv)
    {
        var list = new List<DiscoveredPeer>();
        if (!conv.IsGroup && conv.PeerId.HasValue)
        {
            if (_peers.TryGetValue(conv.PeerId.Value, out var peer))
                list.Add(peer);
        }
        else if (conv.IsGroup)
        {
            var ids = conv.MemberPeerIdsCsv
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty && g != LocalPeerId);
            foreach (var id in ids)
            {
                if (_peers.TryGetValue(id, out var peer))
                    list.Add(peer);
            }
        }
        return list;
    }

    private P2pEncryptedEnvelope EncryptForConversationOrPeer(ChatConversation conv, DiscoveredPeer peer, string json)
    {
        if (conv.IsGroup && !string.IsNullOrWhiteSpace(conv.GroupKeyBase64))
        {
            var groupKey = Convert.FromBase64String(conv.GroupKeyBase64);
            var (cipher, nonce, tag) = E2eeCrypto.EncryptText(groupKey, json);
            return new P2pEncryptedEnvelope(conv.Id, true, LocalPeerId, LocalPublicKeyBase64, cipher, nonce, tag);
        }

        var aesKey = E2eeCrypto.DeriveSharedAesKey(_privateKeyBase64, peer.PublicKeyBase64);
        var (c, n, t) = E2eeCrypto.EncryptText(aesKey, json);
        return new P2pEncryptedEnvelope(conv.Id, false, LocalPeerId, LocalPublicKeyBase64, c, n, t);
    }

    public async Task<ChatConversation> CreateGroupAsync(string title, IReadOnlyList<DiscoveredPeer> members, CancellationToken ct = default)
    {
        var groupKeyBase64 = E2eeCrypto.GenerateSymmetricKeyBase64();
        var memberIds = members.Select(m => m.PeerId).Append(LocalPeerId).Distinct().ToList();
        var group = await chatRepo.CreateGroupConversationAsync(title, groupKeyBase64, memberIds, ct: ct);

        var invitePayload = JsonSerializer.Serialize(new GroupInvitePayloadDto(
            group.Id, group.Title, groupKeyBase64, memberIds));

        foreach (var member in members)
        {
            try
            {
                var sharedKey = E2eeCrypto.DeriveSharedAesKey(_privateKeyBase64, member.PublicKeyBase64);
                var (cipher, nonce, tag) = E2eeCrypto.EncryptText(sharedKey, invitePayload);
                var envelope = new P2pEncryptedEnvelope(
                    group.Id, true, LocalPeerId, LocalPublicKeyBase64, cipher, nonce, tag);

                var resp = await _http.PostAsync(
                    $"http://{member.IpAddress}:{member.MessengerPort}/p2p/group-invite",
                    new StringContent(JsonSerializer.Serialize(envelope), Encoding.UTF8, "application/json"),
                    ct);
                resp.EnsureSuccessStatusCode();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha ao enviar convite de grupo para {Peer}", member.UserName);
            }
        }

        ConversationUpdated?.Invoke(this, group);
        return group;
    }

    private async Task DispatchEncryptedMessageAsync(
        ChatConversation conv,
        ChatMessage msg,
        DecryptedPayloadDto payload,
        CancellationToken ct)
    {
        var jsonPayload = JsonSerializer.Serialize(payload);
        DateTime? firstDeliveredUtc = null;

        if (!conv.IsGroup && conv.PeerId.HasValue)
        {
            if (_peers.TryGetValue(conv.PeerId.Value, out var peer))
            {
                var aesKey = E2eeCrypto.DeriveSharedAesKey(_privateKeyBase64, peer.PublicKeyBase64);
                var (cipher, nonce, tag) = E2eeCrypto.EncryptText(aesKey, jsonPayload);
                var env = new P2pEncryptedEnvelope(conv.Id, false, LocalPeerId, LocalPublicKeyBase64, cipher, nonce, tag);
                firstDeliveredUtc = await PostEnvelopeAsync(peer, env, ct);
            }
        }
        else if (conv.IsGroup && !string.IsNullOrWhiteSpace(conv.GroupKeyBase64))
        {
            var groupKey = Convert.FromBase64String(conv.GroupKeyBase64);
            var (cipher, nonce, tag) = E2eeCrypto.EncryptText(groupKey, jsonPayload);
            var env = new P2pEncryptedEnvelope(conv.Id, true, LocalPeerId, LocalPublicKeyBase64, cipher, nonce, tag);

            var memberIds = conv.MemberPeerIdsCsv
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty && g != LocalPeerId);

            foreach (var mid in memberIds)
            {
                if (_peers.TryGetValue(mid, out var peer))
                {
                    var ack = await PostEnvelopeAsync(peer, env, ct);
                    firstDeliveredUtc ??= ack;
                }
            }
        }

        if (firstDeliveredUtc.HasValue)
        {
            msg.ReceivedAtUtc = firstDeliveredUtc.Value;
            msg.Status = MessageDeliveryStatus.Delivered;
            await chatRepo.MarkMessageDeliveredAsync(msg.Id, firstDeliveredUtc.Value, ct);
        }
        else
        {
            msg.Status = MessageDeliveryStatus.Sent;
        }
    }

    private async Task<DateTime?> PostEnvelopeAsync(DiscoveredPeer peer, P2pEncryptedEnvelope env, CancellationToken ct)
    {
        try
        {
            var resp = await _http.PostAsync(
                $"http://{peer.IpAddress}:{peer.MessengerPort}/p2p/message",
                new StringContent(JsonSerializer.Serialize(env), Encoding.UTF8, "application/json"),
                ct);
            if (!resp.IsSuccessStatusCode) return null;

            var ackJson = await resp.Content.ReadAsStringAsync(ct);
            var ack = JsonSerializer.Deserialize<DeliveryAckDto>(ackJson, JsonOpts);
            return ack?.ReceivedAtUtc ?? DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao enviar mensagem P2P para {Peer}", peer.UserName);
            return null;
        }
    }

    private async Task<IResult> HandleIncomingMessageAsync(HttpContext ctx)
    {
        var env = await JsonSerializer.DeserializeAsync<P2pEncryptedEnvelope>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
        if (env is null) return Results.BadRequest();

        string plaintextJson;
        if (env.IsGroup)
        {
            var group = await chatRepo.GetConversationByIdAsync(env.ConversationId, ctx.RequestAborted);
            if (group is null || string.IsNullOrWhiteSpace(group.GroupKeyBase64))
                return Results.NotFound();

            var key = Convert.FromBase64String(group.GroupKeyBase64);
            plaintextJson = E2eeCrypto.DecryptText(key, env.CipherBase64, env.NonceBase64, env.TagBase64);
        }
        else
        {
            var key = E2eeCrypto.DeriveSharedAesKey(_privateKeyBase64, env.SenderPublicKeyBase64);
            plaintextJson = E2eeCrypto.DecryptText(key, env.CipherBase64, env.NonceBase64, env.TagBase64);
        }

        var payload = JsonSerializer.Deserialize<DecryptedPayloadDto>(plaintextJson);
        if (payload is null) return Results.BadRequest();

        var receivedUtc = DateTime.UtcNow;
        var targetConversationId = payload.ConversationId;

        if (!payload.IsGroup)
        {
            var conv = await chatRepo.GetOrCreateDirectConversationAsync(
                payload.SenderPeerId, payload.SenderName, env.SenderPublicKeyBase64, ctx.RequestAborted);
            targetConversationId = conv.Id;
        }

        string? savedFilePath = null;
        long? fileSize = null;
        if (payload.Kind == ChatMessageKind.File &&
            !string.IsNullOrWhiteSpace(payload.FileName) &&
            !string.IsNullOrWhiteSpace(payload.FileContentBase64))
        {
            var chatFilesDir = Path.Combine(paths.AttachmentsDirectory, "Chat");
            Directory.CreateDirectory(chatFilesDir);
            var safeName = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Path.GetFileName(payload.FileName)}";
            savedFilePath = Path.Combine(chatFilesDir, safeName);
            var fileBytes = Convert.FromBase64String(payload.FileContentBase64);
            await File.WriteAllBytesAsync(savedFilePath, fileBytes, ctx.RequestAborted);
            fileSize = fileBytes.LongLength;
        }

        var incomingMsg = new ChatMessage
        {
            Id = payload.MessageId,
            ConversationId = targetConversationId,
            SenderPeerId = payload.SenderPeerId,
            SenderName = payload.SenderName,
            IsOutgoing = false,
            Kind = payload.Kind,
            TextContent = payload.TextContent,
            FileName = payload.FileName,
            FileSizeBytes = fileSize,
            LocalFilePath = savedFilePath,
            SharedNoteId = payload.SharedNoteId,
            SharedNoteTitle = payload.SharedNoteTitle,
            SharedNoteContent = payload.SharedNoteContent,
            SharedNoteMode = payload.SharedNoteMode,
            SentAtUtc = payload.SentAtUtc,
            ReceivedAtUtc = receivedUtc,
            Status = MessageDeliveryStatus.Delivered
        };

        await chatRepo.AddMessageAsync(incomingMsg, ctx.RequestAborted);
        MessageReceived?.Invoke(this, incomingMsg);
        return Results.Ok(new DeliveryAckDto(receivedUtc));
    }

    private async Task<IResult> HandleIncomingGroupInviteAsync(HttpContext ctx)
    {
        var env = await JsonSerializer.DeserializeAsync<P2pEncryptedEnvelope>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
        if (env is null) return Results.BadRequest();

        var key = E2eeCrypto.DeriveSharedAesKey(_privateKeyBase64, env.SenderPublicKeyBase64);
        var json = E2eeCrypto.DecryptText(key, env.CipherBase64, env.NonceBase64, env.TagBase64);
        var invite = JsonSerializer.Deserialize<GroupInvitePayloadDto>(json);
        if (invite is null) return Results.BadRequest();

        var group = await chatRepo.CreateGroupConversationAsync(
            invite.Title, invite.GroupKeyBase64, invite.MemberPeerIds, fixedId: invite.GroupId, ct: ctx.RequestAborted);
        ConversationUpdated?.Invoke(this, group);
        return Results.Ok();
    }

    private async Task<IResult> HandleIncomingNoteRevokeAsync(HttpContext ctx)
    {
        var env = await JsonSerializer.DeserializeAsync<P2pEncryptedEnvelope>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
        if (env is null) return Results.BadRequest();

        string json;
        if (env.IsGroup)
        {
            var group = await chatRepo.GetConversationByIdAsync(env.ConversationId, ctx.RequestAborted);
            if (group is null || string.IsNullOrWhiteSpace(group.GroupKeyBase64)) return Results.NotFound();
            json = E2eeCrypto.DecryptText(Convert.FromBase64String(group.GroupKeyBase64), env.CipherBase64, env.NonceBase64, env.TagBase64);
        }
        else
        {
            var key = E2eeCrypto.DeriveSharedAesKey(_privateKeyBase64, env.SenderPublicKeyBase64);
            json = E2eeCrypto.DecryptText(key, env.CipherBase64, env.NonceBase64, env.TagBase64);
        }

        var revoke = JsonSerializer.Deserialize<NoteRevokeDto>(json);
        if (revoke is null) return Results.BadRequest();

        await chatRepo.MarkMessageShareRevokedAsync(revoke.MessageId, ctx.RequestAborted);
        NoteShareRevoked?.Invoke(this, revoke.MessageId);
        return Results.Ok();
    }

    private async Task<IResult> HandleIncomingNoteEditAsync(HttpContext ctx)
    {
        var env = await JsonSerializer.DeserializeAsync<P2pEncryptedEnvelope>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
        if (env is null) return Results.BadRequest();

        var key = E2eeCrypto.DeriveSharedAesKey(_privateKeyBase64, env.SenderPublicKeyBase64);
        var json = E2eeCrypto.DecryptText(key, env.CipherBase64, env.NonceBase64, env.TagBase64);
        var edit = JsonSerializer.Deserialize<NoteEditDto>(json);
        if (edit is null) return Results.BadRequest();

        var grant = await chatRepo.GetNoteShareGrantAsync(edit.NoteId, edit.ConversationId, env.SenderPeerId, ctx.RequestAborted);
        if (grant is null || grant.IsRevoked || grant.AccessMode != ShareAccessMode.ReadWrite)
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var note = await memoRepo.GetByIdAsync(edit.NoteId, ctx.RequestAborted);
        if (note is null) return Results.NotFound();

        note.Title = string.IsNullOrWhiteSpace(edit.NewTitle) ? note.Title : edit.NewTitle.Trim();
        note.PlainTextContent = edit.NewContent ?? string.Empty;
        await memoRepo.UpdateAsync(note, checkConcurrency: false, ctx.RequestAborted);
        syncBus.Publish(note.Id, NoteChangeKind.Updated, "p2p-edit");
        return Results.Ok();
    }

    private async Task SeedKnownPeersFromHistoryAsync(CancellationToken ct)
    {
        var convs = await chatRepo.GetConversationsAsync(ct);
        foreach (var c in convs.Where(c => !c.IsGroup && c.PeerId.HasValue))
        {
            var pid = c.PeerId!.Value;
            if (!_peers.ContainsKey(pid))
            {
                _peers[pid] = new DiscoveredPeer(
                    pid,
                    c.Title,
                    string.Empty,
                    0,
                    c.PeerPublicKeyBase64 ?? string.Empty,
                    DateTime.MinValue,
                    UserPresenceStatus.Offline);
            }
        }
    }

    private async Task FetchPeerAvatarAsync(DiscoveredPeer peer)
    {
        if (string.IsNullOrWhiteSpace(peer.IpAddress) || peer.MessengerPort <= 0) return;
        try
        {
            var json = await _http.GetStringAsync($"http://{peer.IpAddress}:{peer.MessengerPort}/p2p/avatar");
            var dto = JsonSerializer.Deserialize<AvatarDto>(json, JsonOpts);
            if (dto?.AvatarBase64 is not null && _peers.TryGetValue(peer.PeerId, out var current))
            {
                if (current.AvatarBase64 != dto.AvatarBase64)
                {
                    _peers[peer.PeerId] = current with { AvatarBase64 = dto.AvatarBase64 };
                    PeersUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch { }
    }

    private async Task EnsureIdentityAsync(CancellationToken ct)
    {
        var s = settingsService.Current;
        var changed = false;

        if (s.PeerId == Guid.Empty)
        {
            s.PeerId = Guid.NewGuid();
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(s.IdentityPublicKeyBase64) ||
            string.IsNullOrWhiteSpace(s.IdentityPrivateKeyBase64))
        {
            var (pub, priv) = E2eeCrypto.GenerateIdentityKeyPair();
            s.IdentityPublicKeyBase64 = pub;
            s.IdentityPrivateKeyBase64 = priv;
            changed = true;
        }

        if (changed)
            await settingsService.SaveAsync(s, ct);

        LocalPeerId = s.PeerId;
        LocalPublicKeyBase64 = s.IdentityPublicKeyBase64!;
        _privateKeyBase64 = s.IdentityPrivateKeyBase64!;
    }

    private async Task RunUdpDiscoveryAsync(CancellationToken ct)
    {
        var discoveryPort = settingsService.Current.DiscoveryPort;
        using var udp = new UdpClient();
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, discoveryPort));
        udp.EnableBroadcast = true;

        // Listener loop
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var res = await udp.ReceiveAsync(ct);
                    var json = Encoding.UTF8.GetString(res.Buffer);
                    var beacon = JsonSerializer.Deserialize<PeerBeaconDto>(json);
                    if (beacon is null || beacon.PeerId == LocalPeerId) continue;

                    var ip = res.RemoteEndPoint.Address.ToString();
                    var hadPeer = _peers.TryGetValue(beacon.PeerId, out var prev);
                    var updated = new DiscoveredPeer(
                        beacon.PeerId,
                        beacon.UserName,
                        ip,
                        beacon.MessengerPort,
                        beacon.PublicKeyBase64,
                        DateTime.UtcNow,
                        beacon.Status,
                        prev?.AvatarBase64);
                    _peers[beacon.PeerId] = updated;
                    PeersUpdated?.Invoke(this, EventArgs.Empty);
                    if (!hadPeer || prev?.AvatarBase64 is null)
                        _ = FetchPeerAvatarAsync(updated);
                }
                catch (OperationCanceledException) { break; }
                catch { await Task.Delay(500, ct); }
            }
        }, ct);

        // Broadcaster loop
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var beacon = new PeerBeaconDto(
                    LocalPeerId,
                    settingsService.Current.UserName,
                    ListeningPort,
                    LocalPublicKeyBase64,
                    CurrentPresence);
                var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(beacon));
                await udp.SendAsync(bytes, bytes.Length, new IPEndPoint(IPAddress.Broadcast, discoveryPort));
                PeersUpdated?.Invoke(this, EventArgs.Empty);
            }
            catch { }

            try { await Task.Delay(4000, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private static string ResolveLocalIpAddress() => "0.0.0.0";

    private static int FindAvailablePort(int preferredPort)
    {
        for (var port = preferredPort; port < preferredPort + 25; port++)
        {
            try
            {
                using var l = new TcpListener(IPAddress.Any, port);
                l.Start();
                l.Stop();
                return port;
            }
            catch { }
        }
        return preferredPort;
    }

    private static bool IsLocalOrPrivateNetwork(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes();
        if (b.Length != 4) return false;
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private sealed record PeerBeaconDto(Guid PeerId, string UserName, int MessengerPort, string PublicKeyBase64, UserPresenceStatus Status = UserPresenceStatus.Online);
    private sealed record AvatarDto(string? AvatarBase64);
    private sealed record P2pEncryptedEnvelope(Guid ConversationId, bool IsGroup, Guid SenderPeerId, string SenderPublicKeyBase64, string CipherBase64, string NonceBase64, string TagBase64);
    private sealed record DecryptedPayloadDto(Guid MessageId, Guid ConversationId, bool IsGroup, Guid SenderPeerId, string SenderName, ChatMessageKind Kind, string TextContent, string? FileName, string? FileContentBase64, Guid? SharedNoteId, string? SharedNoteTitle, string? SharedNoteContent, ShareAccessMode SharedNoteMode, DateTime SentAtUtc);
    private sealed record GroupInvitePayloadDto(Guid GroupId, string Title, string GroupKeyBase64, List<Guid> MemberPeerIds);
    private sealed record NoteRevokeDto(Guid MessageId, Guid NoteId, Guid ConversationId);
    private sealed record NoteEditDto(Guid NoteId, Guid ConversationId, string NewTitle, string NewContent);
    private sealed record DeliveryAckDto(DateTime ReceivedAtUtc);
}
