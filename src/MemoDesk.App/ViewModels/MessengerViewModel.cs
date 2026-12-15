using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MemoDesk.App.Services;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using WpfApplication = System.Windows.Application;

namespace MemoDesk.App.ViewModels;

public sealed record ShareModeChoice(ShareAccessMode Mode, string Label);

public sealed partial class SelectablePeerItem(DiscoveredPeer peer) : ObservableObject
{
    public DiscoveredPeer Peer { get; } = peer;
    public string DisplayName => $"{peer.UserName} ({peer.IpAddress})";
    [ObservableProperty] private bool _isSelected;
}

public sealed partial class MessengerViewModel : ObservableObject
{
    private readonly IP2pMessengerService _messenger;
    private readonly IChatRepository _chatRepo;
    private readonly IMemoRepository _memoRepo;
    private readonly INoteSyncBus _syncBus;
    private readonly IWidgetManagerService _widgetManager;

    [ObservableProperty] private ChatConversation? _selectedConversation;
    [ObservableProperty] private string _messageDraft = string.Empty;
    [ObservableProperty] private string _newGroupName = string.Empty;
    [ObservableProperty] private bool _isCreatingGroup;
    [ObservableProperty] private string _manualPeerIp = string.Empty;
    [ObservableProperty] private int _manualPeerPort = 5087;
    [ObservableProperty] private int _totalUnreadCount;
    [ObservableProperty] private MemoItem? _selectedNoteToShare;
    [ObservableProperty] private ShareAccessMode _selectedNoteShareMode = ShareAccessMode.ReadOnly;

    public IReadOnlyList<ShareModeChoice> ShareModeChoices { get; } =
    [
        new(ShareAccessMode.ReadOnly, "Somente leitura"),
        new(ShareAccessMode.ReadWrite, "Leitura e escrita")
    ];

    public ObservableCollection<DiscoveredPeer> OnlinePeers { get; } = [];
    public ObservableCollection<SelectablePeerItem> GroupPeerChoices { get; } = [];
    public ObservableCollection<ChatConversation> Conversations { get; } = [];
    public ObservableCollection<ChatMessage> Messages { get; } = [];
    public ObservableCollection<MemoItem> ShareableNotes { get; } = [];

    public bool HasSelectedConversation => SelectedConversation is not null;
    public string LocalEndpointInfo => _messenger.IsRunning
        ? $"Online na porta {_messenger.ListeningPort} • E2EE ativo"
        : "Offline";

    public MessengerViewModel(
        IP2pMessengerService messenger,
        IChatRepository chatRepo,
        IMemoRepository memoRepo,
        INoteSyncBus syncBus,
        IWidgetManagerService widgetManager)
    {
        _messenger = messenger;
        _chatRepo = chatRepo;
        _memoRepo = memoRepo;
        _syncBus = syncBus;
        _widgetManager = widgetManager;

        _messenger.PeersUpdated += (_, _) => WpfApplication.Current?.Dispatcher.InvokeAsync(RefreshPeers);
        _messenger.MessageReceived += (_, msg) => WpfApplication.Current?.Dispatcher.InvokeAsync(() => OnIncomingMessageAsync(msg));
        _messenger.ConversationUpdated += (_, _) => WpfApplication.Current?.Dispatcher.InvokeAsync(RefreshConversationsAsync);
        _messenger.NoteShareRevoked += (_, _) => WpfApplication.Current?.Dispatcher.InvokeAsync(() =>
        {
            if (SelectedConversation is not null)
                return LoadConversationMessagesAsync(SelectedConversation);
            return Task.CompletedTask;
        });
    }

    public async Task InitializeAsync()
    {
        RefreshPeers();
        await RefreshConversationsAsync();
        await RefreshShareableNotesAsync();
        OnPropertyChanged(nameof(LocalEndpointInfo));
    }

    private void RefreshPeers()
    {
        var allPeers = _messenger.GetAllKnownPeers();
        OnlinePeers.Clear();
        GroupPeerChoices.Clear();
        foreach (var p in allPeers)
        {
            OnlinePeers.Add(p);
            if (p.IsOnline)
                GroupPeerChoices.Add(new SelectablePeerItem(p));
        }
    }

    public async Task RefreshShareableNotesAsync()
    {
        var notes = await _memoRepo.QueryAsync(new MemoQueryFilter { IsDeleted = false, IsArchived = false });
        ShareableNotes.Clear();
        foreach (var n in notes)
            ShareableNotes.Add(n);
        SelectedNoteToShare ??= ShareableNotes.FirstOrDefault();
    }

    private bool _suppressSelectionLoad;

    public async Task RefreshConversationsAsync()
    {
        var selectedId = SelectedConversation?.Id;
        var list = await _chatRepo.GetConversationsAsync();

        _suppressSelectionLoad = true;
        try
        {
            Conversations.Clear();
            foreach (var c in list)
                Conversations.Add(c);

            if (selectedId.HasValue)
                SelectedConversation = Conversations.FirstOrDefault(c => c.Id == selectedId.Value);
        }
        finally
        {
            _suppressSelectionLoad = false;
        }

        TotalUnreadCount = await _chatRepo.GetTotalUnreadCountAsync();
    }

    private async Task OnIncomingMessageAsync(ChatMessage msg)
    {
        await RefreshConversationsAsync();
        if (SelectedConversation?.Id == msg.ConversationId)
        {
            Messages.Add(msg);
            await _chatRepo.MarkConversationReadAsync(msg.ConversationId);
            await RefreshConversationsAsync();
        }
    }

    partial void OnSelectedConversationChanged(ChatConversation? value)
    {
        OnPropertyChanged(nameof(HasSelectedConversation));
        if (_suppressSelectionLoad) return;

        if (value is not null)
            _ = LoadConversationMessagesAsync(value);
        else
            Messages.Clear();
    }

    private async Task LoadConversationMessagesAsync(ChatConversation conv)
    {
        var msgs = await _chatRepo.GetMessagesAsync(conv.Id);
        Messages.Clear();
        foreach (var m in msgs)
            Messages.Add(m);

        if (conv.UnreadCount > 0)
        {
            await _chatRepo.MarkConversationReadAsync(conv.Id);
            await RefreshConversationsAsync();
        }
    }

    [RelayCommand]
    private async Task StartDirectChatAsync(DiscoveredPeer? peer)
    {
        if (peer is null) return;
        var conv = await _chatRepo.GetOrCreateDirectConversationAsync(peer.PeerId, peer.UserName, peer.PublicKeyBase64);
        await RefreshConversationsAsync();
        SelectedConversation = Conversations.FirstOrDefault(c => c.Id == conv.Id) ?? conv;
    }

    [RelayCommand]
    private async Task SendTextAsync()
    {
        if (SelectedConversation is null || string.IsNullOrWhiteSpace(MessageDraft)) return;
        var text = MessageDraft.Trim();
        MessageDraft = string.Empty;

        var msg = await _messenger.SendTextMessageAsync(SelectedConversation.Id, text);
        Messages.Add(msg);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task SendFileAsync()
    {
        if (SelectedConversation is null) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Enviar arquivo criptografado",
            Filter = "Todos os arquivos (*.*)|*.*"
        };
        if (dialog.ShowDialog() != true) return;

        var msg = await _messenger.SendFileMessageAsync(SelectedConversation.Id, dialog.FileName);
        Messages.Add(msg);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task ShareSelectedNoteAsync()
    {
        if (SelectedConversation is null || SelectedNoteToShare is null) return;
        var msg = await _messenger.SendNoteShareMessageAsync(SelectedConversation.Id, SelectedNoteToShare, SelectedNoteShareMode);
        Messages.Add(msg);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task RevokeNoteShareAsync(ChatMessage? msg)
    {
        if (msg is null || msg.Kind != ChatMessageKind.NoteShare || msg.IsShareRevoked) return;
        await _messenger.RevokeNoteShareAsync(msg);
        if (SelectedConversation is not null)
            await LoadConversationMessagesAsync(SelectedConversation);
    }

    [RelayCommand]
    private void OpenSharedNote(ChatMessage? msg)
    {
        if (msg is null || msg.Kind != ChatMessageKind.NoteShare) return;
        if (msg.IsShareRevoked)
        {
            System.Windows.MessageBox.Show(
                "O acesso a esta nota foi revogado pelo remetente.",
                "Acesso revogado — MemoDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
        var win = new Views.SharedNoteViewerWindow(msg, _messenger);
        win.ShowDialog();
    }

    [RelayCommand]
    private void ToggleCreateGroup() => IsCreatingGroup = !IsCreatingGroup;

    [RelayCommand]
    private async Task CreateGroupAsync()
    {
        var name = NewGroupName.Trim();
        var members = GroupPeerChoices.Where(p => p.IsSelected).Select(p => p.Peer).ToList();
        if (string.IsNullOrEmpty(name) || members.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "Informe o nome do grupo e selecione pelo menos um usuário online.",
                "Novo grupo — MemoDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var group = await _messenger.CreateGroupAsync(name, members);
        NewGroupName = string.Empty;
        IsCreatingGroup = false;
        await RefreshConversationsAsync();
        SelectedConversation = Conversations.FirstOrDefault(c => c.Id == group.Id) ?? group;
    }

    [RelayCommand]
    private async Task ConnectManualPeerAsync()
    {
        if (string.IsNullOrWhiteSpace(ManualPeerIp)) return;
        var ok = await _messenger.TryConnectManualPeerAsync(ManualPeerIp.Trim(), ManualPeerPort);
        if (!ok)
        {
            System.Windows.MessageBox.Show(
                $"Não foi possível conectar em {ManualPeerIp}:{ManualPeerPort}.",
                "Conexão P2P — MemoDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        else
        {
            ManualPeerIp = string.Empty;
        }
    }

    [RelayCommand]
    private void OpenReceivedFile(ChatMessage? msg)
    {
        if (msg?.LocalFilePath is null || !File.Exists(msg.LocalFilePath)) return;
        Process.Start(new ProcessStartInfo(msg.LocalFilePath) { UseShellExecute = true });
    }

    [RelayCommand]
    private async Task ImportSharedNoteAsync(ChatMessage? msg)
    {
        if (msg is null || msg.Kind != ChatMessageKind.NoteShare) return;
        var created = await _memoRepo.CreateAsync(new MemoItem
        {
            Title = msg.SharedNoteTitle ?? "Nota recebida",
            PlainTextContent = msg.SharedNoteContent ?? string.Empty,
            Type = MemoItemType.Note,
            IsWidgetOpen = true
        });
        _syncBus.Publish(created.Id, NoteChangeKind.Created);
        await _widgetManager.OpenOrFocusWidgetAsync(created.Id);
    }
}
