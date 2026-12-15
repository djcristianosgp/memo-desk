using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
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
    IChatIdentityService identityService,
    IContactService contactService,
    ISettingsService settingsService,
    IAppPaths paths,
    ILogger<P2pMessengerService> logger) : IP2pMessengerService
{
    private const int FileChunkSizeBytes = 64 * 1024;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<Guid, DiscoveredPeer> _peers = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _seenNonces = new();
    private readonly ConcurrentDictionary<Guid, FileTransferAssembly> _incomingTransfers = new();
    private readonly SemaphoreSlim _outboxGate = new(1, 1);
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private WebApplication? _server;
    private CancellationTokenSource? _cts;
    private string _localIp = "127.0.0.1";

    public Guid LocalPeerId => identityService.LocalPeerId;
    public string LocalPublicKeyBase64 => identityService.EcdhPublicKeyBase64;
    public string LocalSigningPublicKeyBase64 => identityService.EcdsaPublicKeyBase64;
    public string LocalFingerprint => identityService.Fingerprint;
    public int ListeningPort { get; private set; }
    public bool IsRunning => _server is not null;
    public UserPresenceStatus CurrentPresence { get; private set; } = UserPresenceStatus.Online;

    public event EventHandler? PeersUpdated;
    public event EventHandler<ChatMessage>? MessageReceived;
    public event EventHandler<ChatConversation>? ConversationUpdated;
    public event EventHandler<Guid>? NoteShareRevoked;
    public event EventHandler<ChatContact>? ContactKeyChanged;
    public event EventHandler<(Guid ConversationId, Guid PeerId, string UserName)>? TypingReceived;

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (_server is not null) return;

        await identityService.EnsureInitializedAsync(ct);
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
            LocalSigningPublicKeyBase64,
            CurrentPresence)));

        app.MapGet("/p2p/avatar", () => Results.Ok(new AvatarDto(settingsService.Current.UserAvatarBase64)));
        app.MapPost("/p2p/message", (Delegate)HandleIncomingMessageAsync);
        app.MapPost("/p2p/group-invite", (Delegate)HandleIncomingGroupInviteAsync);
        app.MapPost("/p2p/note-revoke", (Delegate)HandleIncomingNoteRevokeAsync);
        app.MapPost("/p2p/note-edit", (Delegate)HandleIncomingNoteEditAsync);
        app.MapPost("/p2p/file-chunk", (Delegate)HandleIncomingFileChunkAsync);
        app.MapPost("/p2p/typing", (Delegate)HandleIncomingTypingAsync);

        await app.StartAsync(ct);
        _server = app;

        _ = RunUdpDiscoveryAsync(_cts.Token);
        _ = RunOutboxWorkerAsync(_cts.Token);
        logger.LogInformation("P2P Messenger iniciado em {Ip}:{Port} (Fingerprint: {Fp})", _localIp, ListeningPort, LocalFingerprint);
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

            await RegisterOrUpdatePeerAsync(beacon, ipAddress, ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao conectar manualmente em {Ip}:{Port}", ipAddress, port);
            return false;
        }
    }

    public async Task<ChatMessage> SendTextMessageAsync(
        Guid conversationId,
        string text,
        Guid? replyToMessageId = null,
        CancellationToken ct = default)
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
            ReplyToMessageId = replyToMessageId,
            SentAtUtc = DateTime.UtcNow,
            Status = MessageDeliveryStatus.Queued
        };

        await chatRepo.AddMessageAsync(msg, ct);
        await EnqueueForRecipientsAsync(conv, msg.Id, ct);
        await ProcessOutboxOnceAsync(ct);
        return await chatRepo.GetMessageByIdAsync(msg.Id, ct) ?? msg;
    }

    public async Task<ChatMessage> SendFileMessageAsync(
        Guid conversationId,
        string filePath,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Arquivo não encontrado.", filePath);

        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length > settingsService.Current.MaxFileTransferBytes)
            throw new InvalidOperationException("O arquivo excede o limite máximo configurado.");

        var conv = await chatRepo.GetConversationByIdAsync(conversationId, ct)
            ?? throw new InvalidOperationException("Conversa não encontrada.");

        var sha256 = await E2eeCrypto.ComputeFileSha256HexAsync(filePath, ct);
        var fileName = Path.GetFileName(filePath);

        // Copy to MemoDesk managed storage so original file deletion does not break history
        var chatFilesDir = Path.Combine(paths.AttachmentsDirectory, "Chat");
        Directory.CreateDirectory(chatFilesDir);
        var managedPath = Path.Combine(chatFilesDir, $"{Guid.NewGuid():N}_{fileName}");
        File.Copy(filePath, managedPath, overwrite: true);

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
            FileSizeBytes = fileInfo.Length,
            LocalFilePath = managedPath,
            SentAtUtc = DateTime.UtcNow,
            Status = MessageDeliveryStatus.Sending
        };

        await chatRepo.AddMessageAsync(msg, ct);
        var attachment = await chatRepo.AddAttachmentAsync(new ChatAttachment
        {
            MessageId = msg.Id,
            FileName = fileName,
            FileSizeBytes = fileInfo.Length,
            Sha256 = sha256,
            LocalFilePath = managedPath,
            TransferStatus = FileTransferStatus.InProgress
        }, ct);

        var targets = ResolveTargetPeers(conv);
        var totalChunks = (int)Math.Max(1, Math.Ceiling((double)fileInfo.Length / FileChunkSizeBytes));
        var buffer = new byte[FileChunkSizeBytes];
        var anyDelivered = false;

        foreach (var peer in targets)
        {
            await using var fs = File.OpenRead(managedPath);
            for (var chunkIdx = 0; chunkIdx < totalChunks; chunkIdx++)
            {
                ct.ThrowIfCancellationRequested();
                var read = await fs.ReadAsync(buffer, ct);
                var slice = read == buffer.Length ? buffer : buffer[..read];
                var key = DerivePeerOrGroupKey(conv, peer);
                var (cipher, nonce, tag) = E2eeCrypto.EncryptBytes(key, slice);

                var chunkDto = new FileChunkEnvelope(
                    msg.Id, conv.Id, conv.IsGroup, LocalPeerId, settingsService.Current.UserName,
                    LocalPublicKeyBase64, LocalSigningPublicKeyBase64,
                    fileName, fileInfo.Length, sha256, chunkIdx, totalChunks,
                    cipher, nonce, tag, msg.SentAtUtc,
                    SignEnvelope(msg.Id, conv.Id, msg.SentAtUtc, cipher));

                var resp = await _http.PostAsync(
                    $"http://{peer.IpAddress}:{peer.MessengerPort}/p2p/file-chunk",
                    new StringContent(JsonSerializer.Serialize(chunkDto), Encoding.UTF8, "application/json"),
                    ct);
                resp.EnsureSuccessStatusCode();

                progress?.Report((double)(chunkIdx + 1) / totalChunks * 100.0);
                if (chunkIdx == totalChunks - 1)
                {
                    anyDelivered = true;
                    await chatRepo.UpsertReceiptAsync(msg.Id, peer.PeerId, DateTime.UtcNow, null, ct);
                }
            }
        }

        attachment.TransferStatus = anyDelivered ? FileTransferStatus.Completed : FileTransferStatus.Failed;
        attachment.BytesTransferred = fileInfo.Length;
        await chatRepo.UpdateAttachmentAsync(attachment, ct);

        if (anyDelivered)
            await chatRepo.MarkMessageDeliveredAsync(msg.Id, DateTime.UtcNow, ct);

        return await chatRepo.GetMessageByIdAsync(msg.Id, ct) ?? msg;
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
            Status = MessageDeliveryStatus.Queued
        };

        await chatRepo.AddMessageAsync(msg, ct);
        await EnqueueForRecipientsAsync(conv, msg.Id, ct);
        await ProcessOutboxOnceAsync(ct);
        return await chatRepo.GetMessageByIdAsync(msg.Id, ct) ?? msg;
    }

    public async Task<ChatMessage> SendChecklistShareMessageAsync(
        Guid conversationId,
        MemoItem checklist,
        ShareAccessMode accessMode = ShareAccessMode.ReadOnly,
        CancellationToken ct = default)
    {
        var conv = await chatRepo.GetConversationByIdAsync(conversationId, ct)
            ?? throw new InvalidOperationException("Conversa não encontrada.");

        await chatRepo.UpsertNoteShareGrantAsync(checklist.Id, conv.Id, conv.PeerId, accessMode, ct);
        var checklistJson = JsonSerializer.Serialize(checklist.ChecklistItems
            .OrderBy(i => i.SortOrder)
            .Select(i => new { i.Id, i.Text, i.IsCompleted, i.SortOrder }));

        var msg = new ChatMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            SenderPeerId = LocalPeerId,
            SenderName = settingsService.Current.UserName,
            IsOutgoing = true,
            Kind = ChatMessageKind.ChecklistShare,
            TextContent = $"Checklist compartilhado: {checklist.Title} ({checklist.CompletedChecklistCount}/{checklist.TotalChecklistCount})",
            SharedNoteId = checklist.Id,
            SharedNoteTitle = checklist.Title,
            SharedNoteContent = checklist.PlainTextContent,
            SharedNoteMode = accessMode,
            SharedChecklistJson = checklistJson,
            SentAtUtc = DateTime.UtcNow,
            Status = MessageDeliveryStatus.Queued
        };

        await chatRepo.AddMessageAsync(msg, ct);
        await EnqueueForRecipientsAsync(conv, msg.Id, ct);
        await ProcessOutboxOnceAsync(ct);
        return await chatRepo.GetMessageByIdAsync(msg.Id, ct) ?? msg;
    }

    public async Task<ChatMessage> SendTaskShareMessageAsync(
        Guid conversationId,
        MemoItem task,
        string? assigneeName = null,
        CancellationToken ct = default)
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
            Kind = ChatMessageKind.TaskShare,
            TextContent = string.IsNullOrWhiteSpace(assigneeName)
                ? $"Tarefa compartilhada: {task.Title}"
                : $"Tarefa atribuída a {assigneeName}: {task.Title}",
            LinkedTaskId = task.Id,
            SharedNoteId = task.Id,
            SharedNoteTitle = task.Title,
            SharedNoteContent = task.PlainTextContent,
            SentAtUtc = DateTime.UtcNow,
            Status = MessageDeliveryStatus.Queued
        };

        await chatRepo.AddMessageAsync(msg, ct);
        await EnqueueForRecipientsAsync(conv, msg.Id, ct);
        await ProcessOutboxOnceAsync(ct);
        return await chatRepo.GetMessageByIdAsync(msg.Id, ct) ?? msg;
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
                var env = CreateSignedEnvelope(conv, peer, Guid.NewGuid(), revokePayload);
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

        var msgId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var aesKey = E2eeCrypto.DeriveSharedAesKeyHkdf(identityService.EcdhPrivateKeyBase64, ownerPeer.PublicKeyBase64);
        var (cipher, nonce, tag) = E2eeCrypto.EncryptText(aesKey, editPayload);
        var env = new P2pEncryptedEnvelope(
            msgId, conv.Id, false, LocalPeerId, LocalPublicKeyBase64, LocalSigningPublicKeyBase64,
            cipher, nonce, tag, now, SignEnvelope(msgId, conv.Id, now, cipher));

        var resp = await _http.PostAsync(
            $"http://{ownerPeer.IpAddress}:{ownerPeer.MessengerPort}/p2p/note-edit",
            new StringContent(JsonSerializer.Serialize(env), Encoding.UTF8, "application/json"),
            ct);

        if (resp.StatusCode == HttpStatusCode.Forbidden)
        {
            await chatRepo.MarkMessageShareRevokedAsync(shareMessage.Id, ct);
            shareMessage.IsShareRevoked = true;
            NoteShareRevoked?.Invoke(this, shareMessage.Id);
            return false;
        }

        return resp.IsSuccessStatusCode;
    }

    public async Task<ChatConversation> CreateGroupAsync(
        string title,
        IReadOnlyList<DiscoveredPeer> members,
        ConversationType type = ConversationType.Group,
        string? department = null,
        CancellationToken ct = default)
    {
        var groupKeyBase64 = E2eeCrypto.GenerateSymmetricKeyBase64();
        var memberIds = members.Select(m => m.PeerId).Append(LocalPeerId).Distinct().ToList();
        var group = await chatRepo.CreateGroupConversationAsync(title, groupKeyBase64, memberIds, type: type, department: department, ct: ct);

        await chatRepo.AddOrReactivateMemberAsync(group.Id, LocalPeerId, settingsService.Current.UserName, ConversationMemberRole.Admin, ct);
        foreach (var member in members)
            await chatRepo.AddOrReactivateMemberAsync(group.Id, member.PeerId, member.UserName, ConversationMemberRole.Member, ct);

        await SendGroupInvitesAsync(group, groupKeyBase64, members, memberIds, ct);
        ConversationUpdated?.Invoke(this, group);
        return group;
    }

    public async Task RotateGroupKeyAndRemoveMemberAsync(Guid conversationId, Guid memberPeerId, CancellationToken ct = default)
    {
        var conv = await chatRepo.GetConversationByIdAsync(conversationId, ct)
            ?? throw new InvalidOperationException("Grupo não encontrado.");

        await chatRepo.RemoveMemberAsync(conversationId, memberPeerId, ct);
        var activeMembers = await chatRepo.GetMembersAsync(conversationId, ct);

        var newKeyBase64 = E2eeCrypto.GenerateSymmetricKeyBase64();
        conv.GroupKeyBase64 = newKeyBase64;
        conv.KeyVersion++;
        conv.MemberPeerIdsCsv = string.Join(",", activeMembers.Select(m => m.PeerId));
        await chatRepo.UpdateConversationAsync(conv, ct);

        var targets = activeMembers
            .Where(m => m.PeerId != LocalPeerId && _peers.ContainsKey(m.PeerId))
            .Select(m => _peers[m.PeerId])
            .ToList();

        await SendGroupInvitesAsync(conv, newKeyBase64, targets, activeMembers.Select(m => m.PeerId).ToList(), ct);
        ConversationUpdated?.Invoke(this, conv);
    }

    public async Task<int> ProcessOutboxOnceAsync(CancellationToken ct = default)
    {
        if (!await _outboxGate.WaitAsync(0, ct)) return 0;
        var deliveredCount = 0;

        try
        {
            var pending = await chatRepo.GetPendingOutboxAsync(DateTime.UtcNow, 25, ct);
            foreach (var entry in pending)
            {
                if (!_peers.TryGetValue(entry.RecipientPeerId, out var peer) || !peer.IsOnline)
                {
                    ScheduleRetry(entry, "Destinatário offline.");
                    await chatRepo.UpdateOutboxEntryAsync(entry, ct);
                    continue;
                }

                var msg = await chatRepo.GetMessageByIdAsync(entry.MessageId, ct);
                var conv = await chatRepo.GetConversationByIdAsync(entry.ConversationId, ct);
                if (msg is null || conv is null)
                {
                    entry.Status = MessageDeliveryStatus.Failed;
                    await chatRepo.UpdateOutboxEntryAsync(entry, ct);
                    continue;
                }

                var payload = new DecryptedPayloadDto(
                    msg.Id, msg.ConversationId, conv.IsGroup, LocalPeerId, msg.SenderName,
                    msg.Kind, msg.TextContent, msg.FileName, null,
                    msg.SharedNoteId, msg.SharedNoteTitle, msg.SharedNoteContent, msg.SharedNoteMode,
                    msg.SharedChecklistJson, msg.LinkedTaskId, msg.ReplyToMessageId, msg.SentAtUtc);

                var env = CreateSignedEnvelope(conv, peer, msg.Id, JsonSerializer.Serialize(payload), msg.SentAtUtc);
                var ackUtc = await PostEnvelopeAsync(peer, env, ct);

                if (ackUtc.HasValue)
                {
                    entry.Status = MessageDeliveryStatus.Delivered;
                    await chatRepo.UpdateOutboxEntryAsync(entry, ct);
                    await chatRepo.UpsertReceiptAsync(msg.Id, peer.PeerId, ackUtc.Value, null, ct);

                    if (!conv.IsGroup)
                    {
                        await chatRepo.MarkMessageDeliveredAsync(msg.Id, ackUtc.Value, ct);
                    }
                    else
                    {
                        var members = await chatRepo.GetMembersAsync(conv.Id, ct);
                        var expectedRecipients = members.Count(m => m.PeerId != LocalPeerId);
                        var receipts = await chatRepo.GetReceiptsAsync(msg.Id, ct);
                        if (expectedRecipients > 0 && receipts.Count >= expectedRecipients)
                            await chatRepo.MarkMessageDeliveredAsync(msg.Id, ackUtc.Value, ct);
                    }
                    deliveredCount++;
                }
                else
                {
                    ScheduleRetry(entry, "Falha de entrega HTTP P2P.");
                    await chatRepo.UpdateOutboxEntryAsync(entry, ct);
                }
            }
        }
        finally
        {
            _outboxGate.Release();
        }

        return deliveredCount;
    }

    private void ScheduleRetry(ChatOutbox entry, string error)
    {
        entry.Attempts++;
        entry.LastError = error;
        if (entry.Attempts >= settingsService.Current.MaxOutboxAttempts)
        {
            entry.Status = MessageDeliveryStatus.Failed;
            return;
        }
        var backoffSeconds = Math.Min(300, 5 * Math.Pow(2, entry.Attempts - 1));
        entry.NextAttemptAtUtc = DateTime.UtcNow.AddSeconds(backoffSeconds);
        entry.Status = MessageDeliveryStatus.Queued;
    }

    private async Task EnqueueForRecipientsAsync(ChatConversation conv, Guid messageId, CancellationToken ct)
    {
        if (!conv.IsGroup && conv.PeerId.HasValue)
        {
            await chatRepo.EnqueueOutboxAsync(new ChatOutbox
            {
                MessageId = messageId,
                ConversationId = conv.Id,
                RecipientPeerId = conv.PeerId.Value
            }, ct);
            return;
        }

        var members = await chatRepo.GetMembersAsync(conv.Id, ct);
        var recipientIds = members.Select(m => m.PeerId).Where(id => id != LocalPeerId).ToList();
        if (recipientIds.Count == 0 && !string.IsNullOrWhiteSpace(conv.MemberPeerIdsCsv))
        {
            recipientIds = conv.MemberPeerIdsCsv
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty && g != LocalPeerId)
                .ToList();
        }

        foreach (var rid in recipientIds)
        {
            await chatRepo.EnqueueOutboxAsync(new ChatOutbox
            {
                MessageId = messageId,
                ConversationId = conv.Id,
                RecipientPeerId = rid
            }, ct);
        }
    }

    private async Task SendGroupInvitesAsync(
        ChatConversation group,
        string groupKeyBase64,
        IReadOnlyList<DiscoveredPeer> members,
        List<Guid> allMemberIds,
        CancellationToken ct)
    {
        var invitePayload = JsonSerializer.Serialize(new GroupInvitePayloadDto(
            group.Id, group.Title, groupKeyBase64, allMemberIds, group.Type, group.Department));

        foreach (var member in members)
        {
            try
            {
                var msgId = Guid.NewGuid();
                var now = DateTime.UtcNow;
                var sharedKey = E2eeCrypto.DeriveSharedAesKeyHkdf(identityService.EcdhPrivateKeyBase64, member.PublicKeyBase64);
                var (cipher, nonce, tag) = E2eeCrypto.EncryptText(sharedKey, invitePayload);
                var envelope = new P2pEncryptedEnvelope(
                    msgId, group.Id, true, LocalPeerId, LocalPublicKeyBase64, LocalSigningPublicKeyBase64,
                    cipher, nonce, tag, now, SignEnvelope(msgId, group.Id, now, cipher));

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
        if (!VerifyEnvelopeSecurity(env, out var statusResult)) return statusResult!;

        var existingMsg = await chatRepo.GetMessageByIdAsync(env.MessageId, ctx.RequestAborted);
        if (existingMsg is not null)
            return Results.Ok(new DeliveryAckDto(existingMsg.ReceivedAtUtc ?? DateTime.UtcNow));

        var contact = await contactService.GetByPeerIdAsync(env.SenderPeerId, ctx.RequestAborted);
        if (contact?.TrustStatus == ContactTrustStatus.Blocked)
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        string plaintextJson;
        try
        {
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
                var key = E2eeCrypto.DeriveSharedAesKeyHkdf(identityService.EcdhPrivateKeyBase64, env.SenderPublicKeyBase64);
                plaintextJson = E2eeCrypto.DecryptText(key, env.CipherBase64, env.NonceBase64, env.TagBase64);
            }
        }
        catch
        {
            return Results.Unauthorized();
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
            SharedNoteId = payload.SharedNoteId,
            SharedNoteTitle = payload.SharedNoteTitle,
            SharedNoteContent = payload.SharedNoteContent,
            SharedNoteMode = payload.SharedNoteMode,
            SharedChecklistJson = payload.SharedChecklistJson,
            LinkedTaskId = payload.LinkedTaskId,
            ReplyToMessageId = payload.ReplyToMessageId,
            SentAtUtc = payload.SentAtUtc,
            ReceivedAtUtc = receivedUtc,
            Status = MessageDeliveryStatus.Delivered
        };

        await chatRepo.AddMessageAsync(incomingMsg, ctx.RequestAborted);
        MessageReceived?.Invoke(this, incomingMsg);
        return Results.Ok(new DeliveryAckDto(receivedUtc));
    }

    private async Task<IResult> HandleIncomingFileChunkAsync(HttpContext ctx)
    {
        var chunk = await JsonSerializer.DeserializeAsync<FileChunkEnvelope>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
        if (chunk is null) return Results.BadRequest();

        if (!VerifySignatureAndReplay(chunk.MessageId, chunk.ConversationId, chunk.SenderPeerId,
            chunk.SentAtUtc, chunk.CipherBase64, chunk.SenderSigningPublicKeyBase64, chunk.SignatureBase64))
            return Results.Unauthorized();

        byte[] plainBytes;
        try
        {
            if (chunk.IsGroup)
            {
                var group = await chatRepo.GetConversationByIdAsync(chunk.ConversationId, ctx.RequestAborted);
                if (group is null || string.IsNullOrWhiteSpace(group.GroupKeyBase64)) return Results.NotFound();
                plainBytes = E2eeCrypto.DecryptBytes(Convert.FromBase64String(group.GroupKeyBase64), chunk.CipherBase64, chunk.NonceBase64, chunk.TagBase64);
            }
            else
            {
                var key = E2eeCrypto.DeriveSharedAesKeyHkdf(identityService.EcdhPrivateKeyBase64, chunk.SenderPublicKeyBase64);
                plainBytes = E2eeCrypto.DecryptBytes(key, chunk.CipherBase64, chunk.NonceBase64, chunk.TagBase64);
            }
        }
        catch
        {
            return Results.Unauthorized();
        }

        var chatFilesDir = Path.Combine(paths.AttachmentsDirectory, "Chat");
        Directory.CreateDirectory(chatFilesDir);
        var assembly = _incomingTransfers.GetOrAdd(chunk.MessageId, _ =>
        {
            var partPath = Path.Combine(chatFilesDir, $"{chunk.MessageId:N}.part");
            return new FileTransferAssembly(partPath, chunk.TotalChunks);
        });

        await assembly.WriteChunkAsync(chunk.ChunkIndex, plainBytes, ctx.RequestAborted);

        if (assembly.IsComplete)
        {
            _incomingTransfers.TryRemove(chunk.MessageId, out _);
            var actualSha = await E2eeCrypto.ComputeFileSha256HexAsync(assembly.PartPath, ctx.RequestAborted);
            if (!actualSha.Equals(chunk.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(assembly.PartPath);
                return Results.BadRequest("SHA-256 inválido.");
            }

            var finalPath = Path.Combine(chatFilesDir, $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Path.GetFileName(chunk.FileName)}");
            File.Move(assembly.PartPath, finalPath, overwrite: true);

            var targetConvId = chunk.ConversationId;
            if (!chunk.IsGroup)
            {
                var conv = await chatRepo.GetOrCreateDirectConversationAsync(
                    chunk.SenderPeerId, chunk.SenderName, chunk.SenderPublicKeyBase64, ctx.RequestAborted);
                targetConvId = conv.Id;
            }

            var msg = new ChatMessage
            {
                Id = chunk.MessageId,
                ConversationId = targetConvId,
                SenderPeerId = chunk.SenderPeerId,
                SenderName = chunk.SenderName,
                IsOutgoing = false,
                Kind = ChatMessageKind.File,
                TextContent = $"Arquivo recebido: {chunk.FileName}",
                FileName = chunk.FileName,
                FileSizeBytes = chunk.TotalBytes,
                LocalFilePath = finalPath,
                SentAtUtc = chunk.SentAtUtc,
                ReceivedAtUtc = DateTime.UtcNow,
                Status = MessageDeliveryStatus.Delivered
            };
            await chatRepo.AddMessageAsync(msg, ctx.RequestAborted);
            await chatRepo.AddAttachmentAsync(new ChatAttachment
            {
                MessageId = msg.Id,
                FileName = chunk.FileName,
                FileSizeBytes = chunk.TotalBytes,
                Sha256 = actualSha,
                LocalFilePath = finalPath,
                TransferStatus = FileTransferStatus.Completed,
                BytesTransferred = chunk.TotalBytes
            }, ctx.RequestAborted);

            MessageReceived?.Invoke(this, msg);
        }

        return Results.Ok();
    }

    private async Task<IResult> HandleIncomingGroupInviteAsync(HttpContext ctx)
    {
        var env = await JsonSerializer.DeserializeAsync<P2pEncryptedEnvelope>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
        if (env is null) return Results.BadRequest();
        if (!VerifyEnvelopeSecurity(env, out var statusResult)) return statusResult!;

        var key = E2eeCrypto.DeriveSharedAesKeyHkdf(identityService.EcdhPrivateKeyBase64, env.SenderPublicKeyBase64);
        var json = E2eeCrypto.DecryptText(key, env.CipherBase64, env.NonceBase64, env.TagBase64);
        var invite = JsonSerializer.Deserialize<GroupInvitePayloadDto>(json);
        if (invite is null) return Results.BadRequest();

        var group = await chatRepo.CreateGroupConversationAsync(
            invite.Title, invite.GroupKeyBase64, invite.MemberPeerIds, fixedId: invite.GroupId,
            type: invite.Type, department: invite.Department, ct: ctx.RequestAborted);
        ConversationUpdated?.Invoke(this, group);
        return Results.Ok();
    }

    private async Task<IResult> HandleIncomingNoteRevokeAsync(HttpContext ctx)
    {
        var env = await JsonSerializer.DeserializeAsync<P2pEncryptedEnvelope>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
        if (env is null) return Results.BadRequest();
        if (!VerifyEnvelopeSecurity(env, out var statusResult)) return statusResult!;

        string json;
        if (env.IsGroup)
        {
            var group = await chatRepo.GetConversationByIdAsync(env.ConversationId, ctx.RequestAborted);
            if (group is null || string.IsNullOrWhiteSpace(group.GroupKeyBase64)) return Results.NotFound();
            json = E2eeCrypto.DecryptText(Convert.FromBase64String(group.GroupKeyBase64), env.CipherBase64, env.NonceBase64, env.TagBase64);
        }
        else
        {
            var key = E2eeCrypto.DeriveSharedAesKeyHkdf(identityService.EcdhPrivateKeyBase64, env.SenderPublicKeyBase64);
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
        if (!VerifyEnvelopeSecurity(env, out var statusResult)) return statusResult!;

        var key = E2eeCrypto.DeriveSharedAesKeyHkdf(identityService.EcdhPrivateKeyBase64, env.SenderPublicKeyBase64);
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

    private bool VerifyEnvelopeSecurity(P2pEncryptedEnvelope env, out IResult? failure)
    {
        failure = null;
        if (!VerifySignatureAndReplay(
            env.MessageId, env.ConversationId, env.SenderPeerId,
            env.SentAtUtc, env.CipherBase64, env.SenderSigningPublicKeyBase64, env.SignatureBase64))
        {
            failure = Results.Unauthorized();
            return false;
        }
        return true;
    }

    private bool VerifySignatureAndReplay(
        Guid messageId,
        Guid conversationId,
        Guid senderPeerId,
        DateTime sentAtUtc,
        string cipherBase64,
        string signingPublicKey,
        string signatureBase64)
    {
        if (Math.Abs((DateTime.UtcNow - sentAtUtc).TotalMinutes) > 10)
            return false;

        var signedBytes = BuildCanonicalBytes(messageId, conversationId, senderPeerId, sentAtUtc, cipherBase64);
        if (!identityService.VerifyPayload(signingPublicKey, signedBytes, signatureBase64))
            return false;

        return true;
    }

    private string SignEnvelope(Guid messageId, Guid conversationId, DateTime sentAtUtc, string cipherBase64)
    {
        var bytes = BuildCanonicalBytes(messageId, conversationId, LocalPeerId, sentAtUtc, cipherBase64);
        return Encoding.UTF8.GetString(identityService.SignPayload(bytes));
    }

    private static byte[] BuildCanonicalBytes(Guid msgId, Guid convId, Guid senderId, DateTime sentAtUtc, string cipher) =>
        Encoding.UTF8.GetBytes($"{msgId:N}|{convId:N}|{senderId:N}|{sentAtUtc:O}|{cipher}");

    private P2pEncryptedEnvelope CreateSignedEnvelope(
        ChatConversation conv,
        DiscoveredPeer peer,
        Guid messageId,
        string jsonPayload,
        DateTime? sentAtUtc = null)
    {
        var ts = sentAtUtc ?? DateTime.UtcNow;
        var key = DerivePeerOrGroupKey(conv, peer);
        var (cipher, nonce, tag) = E2eeCrypto.EncryptText(key, jsonPayload);
        return new P2pEncryptedEnvelope(
            messageId, conv.Id, conv.IsGroup, LocalPeerId, LocalPublicKeyBase64, LocalSigningPublicKeyBase64,
            cipher, nonce, tag, ts, SignEnvelope(messageId, conv.Id, ts, cipher));
    }

    private byte[] DerivePeerOrGroupKey(ChatConversation conv, DiscoveredPeer peer)
    {
        if (conv.IsGroup && !string.IsNullOrWhiteSpace(conv.GroupKeyBase64))
            return Convert.FromBase64String(conv.GroupKeyBase64);

        return E2eeCrypto.DeriveSharedAesKeyHkdf(identityService.EcdhPrivateKeyBase64, peer.PublicKeyBase64);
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
            var ids = conv.Members.Select(m => m.PeerId).Where(id => id != LocalPeerId).ToList();
            if (ids.Count == 0 && !string.IsNullOrWhiteSpace(conv.MemberPeerIdsCsv))
            {
                ids = conv.MemberPeerIdsCsv
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
                    .Where(g => g != Guid.Empty && g != LocalPeerId)
                    .ToList();
            }
            foreach (var id in ids)
            {
                if (_peers.TryGetValue(id, out var peer))
                    list.Add(peer);
            }
        }
        return list;
    }

    private async Task RegisterOrUpdatePeerAsync(PeerBeaconDto beacon, string ip, CancellationToken ct)
    {
        var prevAvatar = _peers.TryGetValue(beacon.PeerId, out var prev) ? prev.AvatarBase64 : null;
        var fp = E2eeCrypto.ComputeFingerprint(beacon.PublicKeyBase64, beacon.SigningPublicKeyBase64);
        var peer = new DiscoveredPeer(
            beacon.PeerId,
            beacon.UserName,
            ip,
            beacon.MessengerPort,
            beacon.PublicKeyBase64,
            DateTime.UtcNow,
            beacon.Status,
            prevAvatar,
            beacon.SigningPublicKeyBase64,
            fp);

        var contact = await contactService.UpsertDiscoveredContactAsync(peer, ct);
        if (contact.TrustStatus == ContactTrustStatus.KeyChanged)
            ContactKeyChanged?.Invoke(this, contact);

        _peers[peer.PeerId] = peer with { TrustStatus = contact.TrustStatus };
        PeersUpdated?.Invoke(this, EventArgs.Empty);
        if (prevAvatar is null)
            _ = FetchPeerAvatarAsync(peer);
    }

    private async Task SeedKnownPeersFromHistoryAsync(CancellationToken ct)
    {
        var contacts = await contactService.GetContactsAsync(ct);
        foreach (var c in contacts)
        {
            _peers[c.PeerId] = new DiscoveredPeer(
                c.PeerId, c.CustomName ?? c.DisplayName, c.LastIpAddress ?? string.Empty, c.LastPort,
                c.PublicKeyBase64, DateTime.MinValue, UserPresenceStatus.Offline, c.AvatarBase64,
                c.SigningPublicKeyBase64, c.Fingerprint, c.TrustStatus);
        }

        var convs = await chatRepo.GetConversationsAsync(ct);
        foreach (var c in convs.Where(c => !c.IsGroup && c.PeerId.HasValue))
        {
            var pid = c.PeerId!.Value;
            if (!_peers.ContainsKey(pid))
            {
                _peers[pid] = new DiscoveredPeer(
                    pid, c.Title, string.Empty, 0, c.PeerPublicKeyBase64 ?? string.Empty,
                    DateTime.MinValue, UserPresenceStatus.Offline);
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
                    var updated = current with { AvatarBase64 = dto.AvatarBase64 };
                    _peers[peer.PeerId] = updated;
                    await contactService.UpsertDiscoveredContactAsync(updated);
                    PeersUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch { }
    }

    private async Task RunOutboxWorkerAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ProcessOutboxOnceAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Erro no worker da Outbox.");
            }

            try { await Task.Delay(5000, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task RunUdpDiscoveryAsync(CancellationToken ct)
    {
        var discoveryPort = settingsService.Current.DiscoveryPort;
        using var udp = new UdpClient();
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, discoveryPort));
        udp.EnableBroadcast = true;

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

                    await RegisterOrUpdatePeerAsync(beacon, res.RemoteEndPoint.Address.ToString(), ct);
                }
                catch (OperationCanceledException) { break; }
                catch { await Task.Delay(500, ct); }
            }
        }, ct);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var beacon = new PeerBeaconDto(
                    LocalPeerId,
                    settingsService.Current.UserName,
                    ListeningPort,
                    LocalPublicKeyBase64,
                    LocalSigningPublicKeyBase64,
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

    private static string ResolveLocalIpAddress()
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var ip in ni.GetIPProperties().UnicastAddresses)
            {
                if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                    return ip.Address.ToString();
            }
        }
        return "127.0.0.1";
    }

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

    public async Task SendTypingAsync(Guid conversationId, CancellationToken ct = default)
    {
        var conv = await chatRepo.GetConversationByIdAsync(conversationId, ct);
        if (conv is null) return;

        var targets = new List<DiscoveredPeer>();
        if (!conv.IsGroup && conv.PeerId.HasValue && _peers.TryGetValue(conv.PeerId.Value, out var directPeer) && directPeer.IsOnline)
        {
            targets.Add(directPeer);
        }
        else if (conv.IsGroup)
        {
            var members = await chatRepo.GetMembersAsync(conv.Id, ct);
            foreach (var m in members)
            {
                if (m.PeerId != LocalPeerId && _peers.TryGetValue(m.PeerId, out var p) && p.IsOnline)
                    targets.Add(p);
            }
        }

        var dto = new TypingDto(conv.Id, LocalPeerId, settingsService.Current.UserName);
        var json = JsonSerializer.Serialize(dto);
        foreach (var peer in targets)
        {
            try
            {
                await _http.PostAsync(
                    $"http://{peer.IpAddress}:{peer.MessengerPort}/p2p/typing",
                    new StringContent(json, Encoding.UTF8, "application/json"),
                    ct);
            }
            catch { }
        }
    }

    private async Task<IResult> HandleIncomingTypingAsync(HttpContext ctx)
    {
        var dto = await JsonSerializer.DeserializeAsync<TypingDto>(ctx.Request.Body, cancellationToken: ctx.RequestAborted);
        if (dto is null) return Results.BadRequest();

        var contact = await contactService.GetByPeerIdAsync(dto.SenderPeerId, ctx.RequestAborted);
        if (contact?.TrustStatus == ContactTrustStatus.Blocked) return Results.StatusCode(403);

        TypingReceived?.Invoke(this, (dto.ConversationId, dto.SenderPeerId, dto.UserName));
        return Results.Ok();
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private sealed class FileTransferAssembly(string partPath, int totalChunks)
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly HashSet<int> _received = [];
        public string PartPath { get; } = partPath;
        public bool IsComplete => _received.Count >= totalChunks;

        public async Task WriteChunkAsync(int index, byte[] data, CancellationToken ct)
        {
            await _gate.WaitAsync(ct);
            try
            {
                await using var fs = new FileStream(PartPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                fs.Seek((long)index * FileChunkSizeBytes, SeekOrigin.Begin);
                await fs.WriteAsync(data, ct);
                _received.Add(index);
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    private sealed record PeerBeaconDto(Guid PeerId, string UserName, int MessengerPort, string PublicKeyBase64, string SigningPublicKeyBase64, UserPresenceStatus Status = UserPresenceStatus.Online);
    private sealed record AvatarDto(string? AvatarBase64);
    private sealed record P2pEncryptedEnvelope(Guid MessageId, Guid ConversationId, bool IsGroup, Guid SenderPeerId, string SenderPublicKeyBase64, string SenderSigningPublicKeyBase64, string CipherBase64, string NonceBase64, string TagBase64, DateTime SentAtUtc, string SignatureBase64);
    private sealed record FileChunkEnvelope(Guid MessageId, Guid ConversationId, bool IsGroup, Guid SenderPeerId, string SenderName, string SenderPublicKeyBase64, string SenderSigningPublicKeyBase64, string FileName, long TotalBytes, string Sha256, int ChunkIndex, int TotalChunks, string CipherBase64, string NonceBase64, string TagBase64, DateTime SentAtUtc, string SignatureBase64);
    private sealed record DecryptedPayloadDto(Guid MessageId, Guid ConversationId, bool IsGroup, Guid SenderPeerId, string SenderName, ChatMessageKind Kind, string TextContent, string? FileName, string? FileContentBase64, Guid? SharedNoteId, string? SharedNoteTitle, string? SharedNoteContent, ShareAccessMode SharedNoteMode, string? SharedChecklistJson, Guid? LinkedTaskId, Guid? ReplyToMessageId, DateTime SentAtUtc);
    private sealed record GroupInvitePayloadDto(Guid GroupId, string Title, string GroupKeyBase64, List<Guid> MemberPeerIds, ConversationType Type = ConversationType.Group, string? Department = null);
    private sealed record NoteRevokeDto(Guid MessageId, Guid NoteId, Guid ConversationId);
    private sealed record NoteEditDto(Guid NoteId, Guid ConversationId, string NewTitle, string NewContent);
    private sealed record DeliveryAckDto(DateTime ReceivedAtUtc);
    private sealed record TypingDto(Guid ConversationId, Guid SenderPeerId, string UserName);
}
