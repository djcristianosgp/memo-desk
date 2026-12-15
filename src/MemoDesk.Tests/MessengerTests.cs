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
}
