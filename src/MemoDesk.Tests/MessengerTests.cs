using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Security;
using MemoDesk.Infrastructure;
using MemoDesk.Infrastructure.Persistence;
using MemoDesk.Network;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MemoDesk.Tests;

public sealed class MessengerTests : IAsyncLifetime
{
    private readonly string _rootAlice = Path.Combine(Path.GetTempPath(), $"MemoDeskAlice_{Guid.NewGuid():N}");
    private readonly string _rootBob = Path.Combine(Path.GetTempPath(), $"MemoDeskBob_{Guid.NewGuid():N}");
    private ServiceProvider _aliceSp = null!;
    private ServiceProvider _bobSp = null!;

    public async Task InitializeAsync()
    {
        _aliceSp = await BuildNodeAsync(_rootAlice, "Alice", 5210, 5220);
        _bobSp = await BuildNodeAsync(_rootBob, "Bob", 5212, 5221);
    }

    private static async Task<ServiceProvider> BuildNodeAsync(string root, string userName, int msgPort, int discPort)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoDeskInfrastructure(root);
        services.AddMemoDeskNetwork();
        var sp = services.BuildServiceProvider();

        await sp.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        var settingsSvc = sp.GetRequiredService<ISettingsService>();
        var s = await settingsSvc.LoadAsync();
        s.UserName = userName;
        s.MessengerPort = msgPort;
        s.DiscoveryPort = discPort;
        await settingsSvc.SaveAsync(s);

        await sp.GetRequiredService<IP2pMessengerService>().StartAsync();
        return sp;
    }

    public async Task DisposeAsync()
    {
        await _aliceSp.GetRequiredService<IP2pMessengerService>().StopAsync();
        await _bobSp.GetRequiredService<IP2pMessengerService>().StopAsync();
        await _aliceSp.DisposeAsync();
        await _bobSp.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_rootAlice, true); } catch { }
        try { Directory.Delete(_rootBob, true); } catch { }
    }

    [Fact]
    public void E2eeCrypto_OnlyIntendedRecipientCanDecrypt()
    {
        var (pubA, privA) = E2eeCrypto.GenerateIdentityKeyPair();
        var (pubB, privB) = E2eeCrypto.GenerateIdentityKeyPair();
        var (_, privEve) = E2eeCrypto.GenerateIdentityKeyPair();

        var keyAB = E2eeCrypto.DeriveSharedAesKey(privA, pubB);
        var (cipher, nonce, tag) = E2eeCrypto.EncryptText(keyAB, "Mensagem secreta P2P");

        var keyBA = E2eeCrypto.DeriveSharedAesKey(privB, pubA);
        Assert.Equal("Mensagem secreta P2P", E2eeCrypto.DecryptText(keyBA, cipher, nonce, tag));

        var keyEve = E2eeCrypto.DeriveSharedAesKey(privEve, pubA);
        Assert.ThrowsAny<Exception>(() => E2eeCrypto.DecryptText(keyEve, cipher, nonce, tag));
    }

    [Fact]
    public async Task DirectMessage_FileExchange_NoteShare_AndGroup_WorkEndToEnd()
    {
        var alice = _aliceSp.GetRequiredService<IP2pMessengerService>();
        var bob = _bobSp.GetRequiredService<IP2pMessengerService>();
        var aliceChat = _aliceSp.GetRequiredService<IChatRepository>();
        var bobChat = _bobSp.GetRequiredService<IChatRepository>();

        // Connect Alice -> Bob directly on localhost
        var connected = await alice.TryConnectManualPeerAsync("127.0.0.1", bob.ListeningPort);
        Assert.True(connected);

        var conv = await aliceChat.GetOrCreateDirectConversationAsync(bob.LocalPeerId, "Bob", bob.LocalPublicKeyBase64);

        // 1. Text message with Sent & Received timestamps
        var sentMsg = await alice.SendTextMessageAsync(conv.Id, "Olá Bob, tudo certo?");
        Assert.Equal(MessageDeliveryStatus.Delivered, sentMsg.Status);
        Assert.NotNull(sentMsg.ReceivedAtUtc);

        // 2. Encrypted file transfer
        var sampleFile = Path.Combine(_rootAlice, "relatorio.txt");
        await File.WriteAllTextAsync(sampleFile, "Conteúdo confidencial");
        var fileMsg = await alice.SendFileMessageAsync(conv.Id, sampleFile);
        Assert.Equal(MessageDeliveryStatus.Delivered, fileMsg.Status);

        // 3. Shared note
        var noteMsg = await alice.SendNoteShareMessageAsync(conv.Id, new MemoItem
        {
            Title = "Pauta Reunião",
            PlainTextContent = "Discutir sprint 2"
        });
        Assert.Equal(MessageDeliveryStatus.Delivered, noteMsg.Status);

        // Verify Bob received all 3 messages in his local DB
        var bobConvs = await bobChat.GetConversationsAsync();
        Assert.Single(bobConvs);
        var bobMsgs = await bobChat.GetMessagesAsync(bobConvs[0].Id);
        Assert.Equal(3, bobMsgs.Count);
        Assert.All(bobMsgs, m => Assert.NotNull(m.ReceivedAtUtc));

        var bobFileMsg = bobMsgs.First(m => m.Kind == ChatMessageKind.File);
        Assert.True(File.Exists(bobFileMsg.LocalFilePath));
        Assert.Equal("Conteúdo confidencial", await File.ReadAllTextAsync(bobFileMsg.LocalFilePath!));

        // 4. Encrypted group creation & group message
        var bobPeer = alice.GetOnlinePeers().First(p => p.PeerId == bob.LocalPeerId);
        var group = await alice.CreateGroupAsync("Equipe Dev", [bobPeer]);
        var grpMsg = await alice.SendTextMessageAsync(group.Id, "Bem-vindos ao grupo!");
        Assert.Equal(MessageDeliveryStatus.Delivered, grpMsg.Status);

        var bobGroup = await bobChat.GetConversationByIdAsync(group.Id);
        Assert.NotNull(bobGroup);
        var bobGroupMsgs = await bobChat.GetMessagesAsync(group.Id);
        Assert.Single(bobGroupMsgs);
        Assert.Equal("Bem-vindos ao grupo!", bobGroupMsgs[0].TextContent);

        // 5. Note share permissions (ReadOnly vs ReadWrite) and Revocation
        await bob.TryConnectManualPeerAsync("127.0.0.1", alice.ListeningPort);
        var bobDirectConvId = bobConvs[0].Id;

        var aliceMemoRepo = _aliceSp.GetRequiredService<IMemoRepository>();
        var editableNote = await aliceMemoRepo.CreateAsync(new MemoItem
        {
            Title = "Nota Colaborativa",
            PlainTextContent = "Texto inicial"
        });

        // ReadOnly share rejects remote edit
        await alice.SendNoteShareMessageAsync(conv.Id, editableNote, ShareAccessMode.ReadOnly);
        var bobMsgsAfterRo = await bobChat.GetMessagesAsync(bobDirectConvId);
        var bobRoShare = bobMsgsAfterRo.Last(m => m.Kind == ChatMessageKind.NoteShare);
        Assert.False(await bob.SendSharedNoteEditAsync(bobRoShare, "Hack", "Nao pode"));

        // ReadWrite share allows remote edit on Alice's note
        var rwShareMsg = await alice.SendNoteShareMessageAsync(conv.Id, editableNote, ShareAccessMode.ReadWrite);
        var bobMsgsAfterRw = await bobChat.GetMessagesAsync(bobDirectConvId);
        var bobRwShare = bobMsgsAfterRw.Last(m => m.Kind == ChatMessageKind.NoteShare);
        Assert.True(await bob.SendSharedNoteEditAsync(bobRwShare, "Nota Editada por Bob", "Texto atualizado"));

        var updatedAliceNote = await aliceMemoRepo.GetByIdAsync(editableNote.Id);
        Assert.Equal("Nota Editada por Bob", updatedAliceNote!.Title);
        Assert.Equal("Texto atualizado", updatedAliceNote.PlainTextContent);

        // Revoke access blocks further edits and marks Bob's message as revoked
        await alice.RevokeNoteShareAsync(rwShareMsg);
        var bobMsgsAfterRevoke = await bobChat.GetMessagesAsync(bobDirectConvId);
        var bobRevokedMsg = bobMsgsAfterRevoke.First(m => m.Id == rwShareMsg.Id);
        Assert.True(bobRevokedMsg.IsShareRevoked);
        Assert.False(await bob.SendSharedNoteEditAsync(bobRwShare, "Depois Revogar", "Bloqueado"));
        // Verify presence status rules (cannot manually set Offline; Busy/Away allowed)
        alice.SetPresence(UserPresenceStatus.Busy);
        Assert.Equal(UserPresenceStatus.Busy, alice.CurrentPresence);
        alice.SetPresence(UserPresenceStatus.Offline);
        Assert.Equal(UserPresenceStatus.Busy, alice.CurrentPresence);
        alice.SetPresence(UserPresenceStatus.Online);
        Assert.Equal(UserPresenceStatus.Online, alice.CurrentPresence);
        Assert.NotEmpty(alice.GetAllKnownPeers());

        // Security rule: unshared private note cannot be modified or accessed by peer
        var privateNote = await aliceMemoRepo.CreateAsync(new MemoItem
        {
            Title = "Nota Privada",
            PlainTextContent = "Segredo exclusivo da Alice",
            IsShared = false
        });
        var forgedShareMsg = new ChatMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = bobDirectConvId,
            SenderPeerId = alice.LocalPeerId,
            SenderName = "Alice",
            IsOutgoing = false,
            Kind = ChatMessageKind.NoteShare,
            SharedNoteId = privateNote.Id,
            SharedNoteMode = ShareAccessMode.ReadWrite,
            IsShareRevoked = false
        };
        Assert.False(await bob.SendSharedNoteEditAsync(forgedShareMsg, "Invadido", "Alterado"));
        var untouched = await aliceMemoRepo.GetByIdAsync(privateNote.Id);
        Assert.Equal("Nota Privada", untouched!.Title);
        Assert.Equal("Segredo exclusivo da Alice", untouched.PlainTextContent);
    }

    [Fact]
    public void E2eeCrypto_Dpapi_And_EcdsaSignature_ProtectAndAuthenticate()
    {
        var (ecdsaPub, ecdsaPriv) = E2eeCrypto.GenerateSigningKeyPair();
        var payload = System.Text.Encoding.UTF8.GetBytes("envelope-autenticado");
        var sig = E2eeCrypto.SignData(ecdsaPriv, payload);

        Assert.True(E2eeCrypto.VerifySignature(ecdsaPub, payload, sig));

        // Tampered payload fails verification
        var tampered = System.Text.Encoding.UTF8.GetBytes("envelope-adulterado");
        Assert.False(E2eeCrypto.VerifySignature(ecdsaPub, tampered, sig));

        // Forged key fails verification
        var (otherPub, _) = E2eeCrypto.GenerateSigningKeyPair();
        Assert.False(E2eeCrypto.VerifySignature(otherPub, payload, sig));

        // DPAPI round-trip
        var protectedSecret = E2eeCrypto.ProtectLocalSecret(ecdsaPriv);
        Assert.NotEqual(ecdsaPriv, protectedSecret);
        Assert.Equal(ecdsaPriv, E2eeCrypto.UnprotectLocalSecret(protectedSecret));
    }

    [Fact]
    public async Task ContactService_DetectsPublicKeyChange()
    {
        var contacts = _aliceSp.GetRequiredService<IContactService>();
        var peerId = Guid.NewGuid();
        var (ecdh1, _) = E2eeCrypto.GenerateIdentityKeyPair();
        var (ecdsa1, _) = E2eeCrypto.GenerateSigningKeyPair();

        var c1 = await contacts.UpsertDiscoveredContactAsync(new DiscoveredPeer(
            peerId, "Carlos", "127.0.0.1", 5087, ecdh1, DateTime.UtcNow, UserPresenceStatus.Online, null, ecdsa1, null, ContactTrustStatus.Untrusted));
        Assert.NotEqual(ContactTrustStatus.KeyChanged, c1.TrustStatus);

        var (ecdh2, _) = E2eeCrypto.GenerateIdentityKeyPair();
        var (ecdsa2, _) = E2eeCrypto.GenerateSigningKeyPair();
        var updated = await contacts.UpsertDiscoveredContactAsync(new DiscoveredPeer(
            peerId, "Carlos", "127.0.0.1", 5087, ecdh2, DateTime.UtcNow, UserPresenceStatus.Online, null, ecdsa2, null, ContactTrustStatus.Untrusted));

        Assert.Equal(ContactTrustStatus.KeyChanged, updated.TrustStatus);
    }

    [Fact]
    public async Task Outbox_QueuesWhenPeerOffline_AndDeliversWhenOnline()
    {
        var offlineRoot = Path.Combine(Path.GetTempPath(), $"MemoDeskCharlie_{Guid.NewGuid():N}");
        var charlieSp = await BuildNodeAsync(offlineRoot, "Charlie", 5214, 5222);
        try
        {
            var alice = _aliceSp.GetRequiredService<IP2pMessengerService>();
            var aliceChat = _aliceSp.GetRequiredService<IChatRepository>();
            var charlie = charlieSp.GetRequiredService<IP2pMessengerService>();
            var charlieChat = charlieSp.GetRequiredService<IChatRepository>();

            await alice.TryConnectManualPeerAsync("127.0.0.1", charlie.ListeningPort);
            var conv = await aliceChat.GetOrCreateDirectConversationAsync(charlie.LocalPeerId, "Charlie", charlie.LocalPublicKeyBase64);

            // Stop Charlie so he goes offline
            await charlie.StopAsync();

            var queuedMsg = await alice.SendTextMessageAsync(conv.Id, "Mensagem enviada enquanto offline");
            Assert.NotEqual(MessageDeliveryStatus.Delivered, queuedMsg.Status);

            // Bring Charlie back online, wait past initial 5s backoff, and flush outbox
            await charlie.StartAsync();
            await alice.TryConnectManualPeerAsync("127.0.0.1", charlie.ListeningPort);
            await Task.Delay(5300);
            await alice.ProcessOutboxOnceAsync();

            var charlieConvs = await charlieChat.GetConversationsAsync();
            Assert.NotEmpty(charlieConvs);
            var charlieMsgs = await charlieChat.GetMessagesAsync(charlieConvs[0].Id);
            Assert.Contains(charlieMsgs, m => m.Id == queuedMsg.Id && m.TextContent == "Mensagem enviada enquanto offline");
        }
        finally
        {
            await charlieSp.DisposeAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(offlineRoot, true); } catch { }
        }
    }

    [Fact]
    public async Task LargeChunkedFile_ChecklistShare_Pagination_GroupRotation_And_TaskFromMessage_Work()
    {
        var alice = _aliceSp.GetRequiredService<IP2pMessengerService>();
        var bob = _bobSp.GetRequiredService<IP2pMessengerService>();
        var aliceChat = _aliceSp.GetRequiredService<IChatRepository>();
        var bobChat = _bobSp.GetRequiredService<IChatRepository>();
        var aliceCollab = _aliceSp.GetRequiredService<ICollaborationService>();

        await alice.TryConnectManualPeerAsync("127.0.0.1", bob.ListeningPort);
        var conv = await aliceChat.GetOrCreateDirectConversationAsync(bob.LocalPeerId, "Bob", bob.LocalPublicKeyBase64);

        // 1. Multi-chunk (>64 KB) encrypted file transfer + SHA-256 verification
        var largeFile = Path.Combine(_rootAlice, "pacote-grande.bin");
        var bytes = new byte[150 * 1024];
        Random.Shared.NextBytes(bytes);
        await File.WriteAllBytesAsync(largeFile, bytes);
        var expectedSha = E2eeCrypto.ComputeSha256Hex(bytes);

        var fileMsg = await alice.SendFileMessageAsync(conv.Id, largeFile);
        Assert.Equal(MessageDeliveryStatus.Delivered, fileMsg.Status);
        var bobConvs = await bobChat.GetConversationsAsync();
        Assert.NotEmpty(bobConvs);
        var bobMsgs = await bobChat.GetMessagesAsync(bobConvs[0].Id);
        var bobLargeFile = bobMsgs.First(m => m.Id == fileMsg.Id);
        Assert.Equal(expectedSha, await E2eeCrypto.ComputeFileSha256HexAsync(bobLargeFile.LocalFilePath!));

        // 2. Checklist share + Task creation from message
        var checklist = new MemoItem
        {
            Title = "Checklist Deploy",
            Type = MemoItemType.Checklist,
            ChecklistItems =
            [
                new ChecklistItem { Text = "Rodar testes", IsCompleted = true },
                new ChecklistItem { Text = "Gerar release", IsCompleted = false }
            ]
        };
        var chkMsg = await alice.SendChecklistShareMessageAsync(conv.Id, checklist);
        Assert.Equal(ChatMessageKind.ChecklistShare, chkMsg.Kind);

        var textMsg = await alice.SendTextMessageAsync(conv.Id, "Revisar contrato até sexta");
        var createdTask = await aliceCollab.CreateTaskFromMessageAsync(
            textMsg,
            "Revisar contrato",
            "Solicitado no chat",
            TaskPriority.High,
            DateTime.UtcNow.AddDays(2),
            ["Ler cláusula 3", "Validar assinatura"]);
        Assert.Equal(MemoItemType.Task, createdTask.Type);
        Assert.Equal(2, createdTask.ChecklistItems.Count);

        // 3. Pagination & search
        var paged = await aliceChat.GetMessagesPagedAsync(conv.Id, 2);
        Assert.Equal(2, paged.Count);
        var searched = await aliceChat.SearchMessagesAsync("contrato", conv.Id);
        Assert.Single(searched);

        // 4. Group key rotation on member removal
        var bobPeer = alice.GetOnlinePeers().First(p => p.PeerId == bob.LocalPeerId);
        var group = await alice.CreateGroupAsync("Canal Tech", [bobPeer], ConversationType.Channel, "Tecnologia");
        var keyBefore = group.GroupKeyBase64;
        await alice.RotateGroupKeyAndRemoveMemberAsync(group.Id, bob.LocalPeerId);
        var updatedGroup = await aliceChat.GetConversationByIdAsync(group.Id);
        Assert.NotEqual(keyBefore, updatedGroup!.GroupKeyBase64);
        Assert.Equal(2, updatedGroup.KeyVersion);
    }
}
