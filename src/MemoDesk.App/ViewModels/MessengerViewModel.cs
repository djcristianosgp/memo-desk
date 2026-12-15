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

public sealed partial class SelectablePeerItem : ObservableObject
{
    public DiscoveredPeer Peer { get; }
    public string DisplayName { get; }
    [ObservableProperty] private bool _isSelected;

    public SelectablePeerItem(DiscoveredPeer peer)
    {
        Peer = peer;
        DisplayName = $"{peer.UserName} ({peer.IpAddress})";
    }
}

public sealed partial class MessengerViewModel : ObservableObject
{
    private const int PageSize = 50;

    private readonly IP2pMessengerService _messenger;
    private readonly IChatRepository _chatRepo;
    private readonly IMemoRepository _memoRepo;
    private readonly INoteSyncBus _syncBus;
    private readonly IWidgetManagerService _widgetManager;
    private readonly IChatIdentityService _identityService;
    private readonly IContactService _contactService;
    private readonly ICollaborationService _collaborationService;

    private int _loadedMessagesCount;
    private DateTime _lastTypingSentUtc = DateTime.MinValue;
    private CancellationTokenSource? _typingClearCts;

    [ObservableProperty] private ChatConversation? _selectedConversation;
    [ObservableProperty] private string _messageDraft = string.Empty;
    [ObservableProperty] private bool _showContactsManager;
    [ObservableProperty] private bool _showMembersPanel;
    [ObservableProperty] private bool _isAttachMenuOpen;
    [ObservableProperty] private bool _isSearchBarOpen;
    [ObservableProperty] private bool _isHeaderMenuOpen;
    [ObservableProperty] private string? _typingIndicatorText;
    [ObservableProperty] private string _newGroupName = string.Empty;
    [ObservableProperty] private bool _newGroupIsChannel;
    [ObservableProperty] private string _newGroupDepartment = "Geral";
    [ObservableProperty] private bool _isCreatingGroup;
    [ObservableProperty] private string _manualPeerIp = string.Empty;
    [ObservableProperty] private int _manualPeerPort = 5087;
    [ObservableProperty] private int _totalUnreadCount;
    [ObservableProperty] private MemoItem? _selectedNoteToShare;
    [ObservableProperty] private MemoItem? _selectedChecklistToShare;
    [ObservableProperty] private MemoItem? _selectedTaskToShare;
    [ObservableProperty] private ShareAccessMode _selectedNoteShareMode = ShareAccessMode.ReadOnly;

    [ObservableProperty] private string _sidebarFilter = "Todas";
    [ObservableProperty] private string _searchHistoryQuery = string.Empty;
    [ObservableProperty] private bool _hasMoreMessages;
    [ObservableProperty] private ChatMessage? _replyToMessage;
    [ObservableProperty] private ChatMessage? _editingMessage;
    [ObservableProperty] private double _fileTransferProgress;
    [ObservableProperty] private bool _isTransferringFile;
    [ObservableProperty] private string? _securityAlertBanner;

    public IReadOnlyList<ShareModeChoice> ShareModeChoices { get; } =
    [
        new(ShareAccessMode.ReadOnly, "Somente leitura"),
        new(ShareAccessMode.ReadWrite, "Leitura e escrita")
    ];

    public ObservableCollection<DiscoveredPeer> OnlinePeers { get; } = [];
    public ObservableCollection<ChatContact> Contacts { get; } = [];
    public ObservableCollection<SelectablePeerItem> GroupPeerChoices { get; } = [];
    public ObservableCollection<ChatConversation> Conversations { get; } = [];
    public ObservableCollection<ChatConversationMember> ConversationMembers { get; } = [];
    public ObservableCollection<ChatMessage> Messages { get; } = [];
    public ObservableCollection<ChatPinnedMessage> PinnedMessages { get; } = [];
    public ObservableCollection<MemoItem> ShareableNotes { get; } = [];
    public ObservableCollection<MemoItem> ShareableChecklists { get; } = [];
    public ObservableCollection<MemoItem> ShareableTasks { get; } = [];

    public bool HasSelectedConversation => SelectedConversation is not null;
    public bool HasReplyTarget => ReplyToMessage is not null;
    public bool HasEditingTarget => EditingMessage is not null;
    public bool HasPinnedMessages => PinnedMessages.Count > 0;
    public bool HasSecurityAlert => !string.IsNullOrWhiteSpace(SecurityAlertBanner);

    public string LocalFingerprint => string.IsNullOrWhiteSpace(_identityService.Fingerprint)
        ? "Inicializando identidade..."
        : $"ID: {_identityService.Fingerprint}";

    public string LocalEndpointInfo => _messenger.IsRunning
        ? $"Online na porta {_messenger.ListeningPort} • ECDSA/ECDH + AES-256-GCM"
        : "Offline";

    public MessengerViewModel(
        IP2pMessengerService messenger,
        IChatRepository chatRepo,
        IMemoRepository memoRepo,
        INoteSyncBus syncBus,
        IWidgetManagerService widgetManager,
        IChatIdentityService identityService,
        IContactService contactService,
        ICollaborationService collaborationService)
    {
        _messenger = messenger;
        _chatRepo = chatRepo;
        _memoRepo = memoRepo;
        _syncBus = syncBus;
        _widgetManager = widgetManager;
        _identityService = identityService;
        _contactService = contactService;
        _collaborationService = collaborationService;

        _messenger.PeersUpdated += (_, _) => WpfApplication.Current?.Dispatcher.InvokeAsync(async () =>
        {
            RefreshPeers();
            await RefreshContactsAsync();
        });
        _messenger.MessageReceived += (_, msg) => WpfApplication.Current?.Dispatcher.InvokeAsync(() => OnIncomingMessageAsync(msg));
        _messenger.ConversationUpdated += (_, _) => WpfApplication.Current?.Dispatcher.InvokeAsync(RefreshConversationsAsync);
        _messenger.NoteShareRevoked += (_, _) => WpfApplication.Current?.Dispatcher.InvokeAsync(() =>
        {
            if (SelectedConversation is not null)
                return LoadConversationMessagesAsync(SelectedConversation);
            return Task.CompletedTask;
        });
        _messenger.ContactKeyChanged += (_, alert) => WpfApplication.Current?.Dispatcher.InvokeAsync(() =>
        {
            SecurityAlertBanner = $"⚠ Alerta de segurança: a chave pública de {alert.DisplayName} foi alterada! Novo fingerprint: {alert.Fingerprint}";
            OnPropertyChanged(nameof(HasSecurityAlert));
            return RefreshContactsAsync();
        });
        _messenger.TypingReceived += (_, evt) => WpfApplication.Current?.Dispatcher.InvokeAsync(async () =>
        {
            if (SelectedConversation?.Id != evt.ConversationId) return;
            TypingIndicatorText = $"{evt.UserName} está digitando...";
            _typingClearCts?.Cancel();
            _typingClearCts = new CancellationTokenSource();
            var token = _typingClearCts.Token;
            try
            {
                await Task.Delay(3000, token);
                TypingIndicatorText = null;
            }
            catch (OperationCanceledException) { }
        });
    }

    public async Task InitializeAsync()
    {
        await _identityService.EnsureInitializedAsync();
        RefreshPeers();
        await RefreshContactsAsync();
        await RefreshConversationsAsync();
        await RefreshShareableNotesAsync();
        OnPropertyChanged(nameof(LocalEndpointInfo));
        OnPropertyChanged(nameof(LocalFingerprint));
    }

    partial void OnReplyToMessageChanged(ChatMessage? value) => OnPropertyChanged(nameof(HasReplyTarget));
    partial void OnEditingMessageChanged(ChatMessage? value) => OnPropertyChanged(nameof(HasEditingTarget));

    partial void OnMessageDraftChanged(string value)
    {
        if (SelectedConversation is null || string.IsNullOrWhiteSpace(value)) return;
        if ((DateTime.UtcNow - _lastTypingSentUtc).TotalSeconds < 2.5) return;
        _lastTypingSentUtc = DateTime.UtcNow;
        _ = _messenger.SendTypingAsync(SelectedConversation.Id);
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

    public async Task RefreshContactsAsync()
    {
        var list = await _contactService.GetContactsAsync();
        Contacts.Clear();
        foreach (var c in list)
            Contacts.Add(c);
    }

    public async Task RefreshShareableNotesAsync()
    {
        var items = await _memoRepo.QueryAsync(new MemoQueryFilter { IsDeleted = false, IsArchived = false });
        ShareableNotes.Clear();
        ShareableChecklists.Clear();
        ShareableTasks.Clear();

        foreach (var item in items)
        {
            if (item.Type == MemoItemType.Note) ShareableNotes.Add(item);
            else if (item.Type == MemoItemType.Checklist) ShareableChecklists.Add(item);
            else if (item.Type == MemoItemType.Task) ShareableTasks.Add(item);
        }

        SelectedNoteToShare ??= ShareableNotes.FirstOrDefault();
        SelectedChecklistToShare ??= ShareableChecklists.FirstOrDefault();
        SelectedTaskToShare ??= ShareableTasks.FirstOrDefault();
    }

    private bool _suppressSelectionLoad;

    public async Task RefreshConversationsAsync()
    {
        var selectedId = SelectedConversation?.Id;
        var all = await _chatRepo.GetConversationsAsync();
        var filtered = all.Where(c => SidebarFilter switch
        {
            "Favoritas" => c.IsFavorite && !c.IsArchived,
            "Não lidas" => c.UnreadCount > 0 && !c.IsArchived,
            "Grupos" => (c.Type == ConversationType.Group || (c.IsGroup && c.Type != ConversationType.Channel)) && !c.IsArchived,
            "Canais" => c.Type == ConversationType.Channel && !c.IsArchived,
            "Arquivadas" => c.IsArchived,
            _ => !c.IsArchived
        }).ToList();

        _suppressSelectionLoad = true;
        try
        {
            Conversations.Clear();
            foreach (var c in filtered)
                Conversations.Add(c);

            if (selectedId.HasValue)
                SelectedConversation = Conversations.FirstOrDefault(c => c.Id == selectedId.Value)
                                       ?? all.FirstOrDefault(c => c.Id == selectedId.Value);
        }
        finally
        {
            _suppressSelectionLoad = false;
        }

        TotalUnreadCount = await _chatRepo.GetTotalUnreadCountAsync();
    }

    [RelayCommand]
    private async Task SetSidebarFilterAsync(string filter)
    {
        SidebarFilter = filter;
        await RefreshConversationsAsync();
    }

    private async Task OnIncomingMessageAsync(ChatMessage msg)
    {
        await RefreshConversationsAsync();
        if (SelectedConversation?.Id == msg.ConversationId)
        {
            if (Messages.All(m => m.Id != msg.Id))
                Messages.Add(msg);
            await _chatRepo.MarkConversationReadAsync(msg.ConversationId);
            await RefreshConversationsAsync();
        }
    }

    partial void OnSelectedConversationChanged(ChatConversation? value)
    {
        OnPropertyChanged(nameof(HasSelectedConversation));
        if (_suppressSelectionLoad) return;

        ReplyToMessage = null;
        EditingMessage = null;

        if (value is not null)
            _ = LoadConversationMessagesAsync(value);
        else
        {
            Messages.Clear();
            PinnedMessages.Clear();
            OnPropertyChanged(nameof(HasPinnedMessages));
        }
    }

    private async Task LoadConversationMessagesAsync(ChatConversation conv)
    {
        var msgs = await _chatRepo.GetMessagesPagedAsync(conv.Id, PageSize);
        _loadedMessagesCount = msgs.Count;
        HasMoreMessages = msgs.Count >= PageSize;

        Messages.Clear();
        foreach (var m in msgs)
            Messages.Add(m);

        var pins = await _chatRepo.GetPinnedMessagesAsync(conv.Id);
        PinnedMessages.Clear();
        foreach (var p in pins)
            PinnedMessages.Add(p);
        OnPropertyChanged(nameof(HasPinnedMessages));

        ConversationMembers.Clear();
        if (conv.IsGroup)
        {
            var members = await _chatRepo.GetMembersAsync(conv.Id);
            foreach (var member in members)
                ConversationMembers.Add(member);
        }

        if (conv.UnreadCount > 0)
        {
            await _chatRepo.MarkConversationReadAsync(conv.Id);
            await RefreshConversationsAsync();
        }
    }

    [RelayCommand]
    private async Task LoadOlderMessagesAsync()
    {
        if (SelectedConversation is null || Messages.Count == 0) return;
        var oldest = Messages.Min(m => m.SentAtUtc);
        var older = await _chatRepo.GetMessagesPagedAsync(SelectedConversation.Id, PageSize, oldest);
        if (older.Count == 0)
        {
            HasMoreMessages = false;
            return;
        }

        _loadedMessagesCount += older.Count;
        HasMoreMessages = older.Count >= PageSize;

        for (var i = older.Count - 1; i >= 0; i--)
        {
            if (Messages.All(m => m.Id != older[i].Id))
                Messages.Insert(0, older[i]);
        }
    }

    [RelayCommand]
    private async Task SearchMessagesAsync()
    {
        if (SelectedConversation is null) return;
        if (string.IsNullOrWhiteSpace(SearchHistoryQuery))
        {
            await LoadConversationMessagesAsync(SelectedConversation);
            return;
        }

        var found = await _chatRepo.SearchMessagesAsync(SearchHistoryQuery.Trim(), SelectedConversation.Id);
        HasMoreMessages = false;
        Messages.Clear();
        foreach (var m in found)
            Messages.Add(m);
    }

    [RelayCommand]
    private async Task ClearHistorySearchAsync()
    {
        SearchHistoryQuery = string.Empty;
        if (SelectedConversation is not null)
            await LoadConversationMessagesAsync(SelectedConversation);
    }

    [RelayCommand]
    private async Task StartDirectChatAsync(DiscoveredPeer? peer)
    {
        if (peer is null) return;
        var conv = await _chatRepo.GetOrCreateDirectConversationAsync(peer.PeerId, peer.UserName, peer.PublicKeyBase64);
        SidebarFilter = "Todas";
        await RefreshConversationsAsync();
        SelectedConversation = Conversations.FirstOrDefault(c => c.Id == conv.Id) ?? conv;
    }

    [RelayCommand]
    private void StartReply(ChatMessage? msg)
    {
        if (msg is null) return;
        EditingMessage = null;
        ReplyToMessage = msg;
    }

    [RelayCommand]
    private void CancelReply() => ReplyToMessage = null;

    [RelayCommand]
    private void StartEdit(ChatMessage? msg)
    {
        if (msg is null || !msg.IsOutgoing || msg.DeletedAtUtc.HasValue) return;
        ReplyToMessage = null;
        EditingMessage = msg;
        MessageDraft = msg.TextContent;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        EditingMessage = null;
        MessageDraft = string.Empty;
    }

    [RelayCommand]
    private async Task SendTextAsync()
    {
        if (SelectedConversation is null || string.IsNullOrWhiteSpace(MessageDraft)) return;
        var text = MessageDraft.Trim();
        MessageDraft = string.Empty;

        if (EditingMessage is not null)
        {
            await _chatRepo.UpdateMessageContentAsync(EditingMessage.Id, text, DateTime.UtcNow);
            EditingMessage = null;
            await LoadConversationMessagesAsync(SelectedConversation);
            return;
        }

        var replyId = ReplyToMessage?.Id;
        ReplyToMessage = null;

        var msg = await _messenger.SendTextMessageAsync(SelectedConversation.Id, text, replyId);
        if (Messages.All(m => m.Id != msg.Id))
            Messages.Add(msg);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task DeleteMessageAsync(ChatMessage? msg)
    {
        if (msg is null || !msg.IsOutgoing) return;
        await _chatRepo.SoftDeleteMessageAsync(msg.Id);
        if (SelectedConversation is not null)
            await LoadConversationMessagesAsync(SelectedConversation);
    }

    [RelayCommand]
    private async Task ReactThumbsUpAsync(ChatMessage? msg) => await AddReactionCoreAsync(msg, "👍");

    [RelayCommand]
    private async Task ReactHeartAsync(ChatMessage? msg) => await AddReactionCoreAsync(msg, "❤️");

    [RelayCommand]
    private async Task ReactCheckAsync(ChatMessage? msg) => await AddReactionCoreAsync(msg, "✅");

    private async Task AddReactionCoreAsync(ChatMessage? msg, string emoji)
    {
        if (msg is null) return;
        await _chatRepo.ToggleReactionAsync(msg.Id, _messenger.LocalPeerId, emoji);
        if (SelectedConversation is not null)
            await LoadConversationMessagesAsync(SelectedConversation);
    }

    [RelayCommand]
    private async Task PinMessageAsync(ChatMessage? msg)
    {
        if (msg is null || SelectedConversation is null) return;
        await _chatRepo.PinMessageAsync(SelectedConversation.Id, msg.Id, _messenger.LocalPeerId);
        await LoadConversationMessagesAsync(SelectedConversation);
    }

    [RelayCommand]
    private async Task UnpinMessageAsync(ChatPinnedMessage? pin)
    {
        if (pin is null || SelectedConversation is null) return;
        await _chatRepo.UnpinMessageAsync(SelectedConversation.Id, pin.MessageId);
        await LoadConversationMessagesAsync(SelectedConversation);
    }

    [RelayCommand]
    private async Task SendFileAsync()
    {
        IsAttachMenuOpen = false;
        if (SelectedConversation is null) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Enviar arquivo criptografado",
            Filter = "Todos os arquivos (*.*)|*.*"
        };
        if (dialog.ShowDialog() != true) return;

        IsTransferringFile = true;
        FileTransferProgress = 0;
        var progress = new Progress<double>(p => FileTransferProgress = p * 100.0);

        try
        {
            var msg = await _messenger.SendFileMessageAsync(SelectedConversation.Id, dialog.FileName, progress);
            if (Messages.All(m => m.Id != msg.Id))
                Messages.Add(msg);
            await RefreshConversationsAsync();
        }
        finally
        {
            IsTransferringFile = false;
            FileTransferProgress = 0;
        }
    }

    [RelayCommand]
    private async Task ShareSelectedNoteAsync()
    {
        IsAttachMenuOpen = false;
        if (SelectedConversation is null || SelectedNoteToShare is null) return;
        var msg = await _messenger.SendNoteShareMessageAsync(SelectedConversation.Id, SelectedNoteToShare, SelectedNoteShareMode);
        if (Messages.All(m => m.Id != msg.Id))
            Messages.Add(msg);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task ShareSelectedChecklistAsync()
    {
        IsAttachMenuOpen = false;
        if (SelectedConversation is null || SelectedChecklistToShare is null) return;
        var msg = await _messenger.SendChecklistShareMessageAsync(SelectedConversation.Id, SelectedChecklistToShare, SelectedNoteShareMode);
        if (Messages.All(m => m.Id != msg.Id))
            Messages.Add(msg);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task ShareSelectedTaskAsync()
    {
        IsAttachMenuOpen = false;
        if (SelectedConversation is null || SelectedTaskToShare is null) return;
        var msg = await _messenger.SendTaskShareMessageAsync(SelectedConversation.Id, SelectedTaskToShare, SelectedConversation.Title);
        if (Messages.All(m => m.Id != msg.Id))
            Messages.Add(msg);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private void CreateTaskFromMessage(ChatMessage? msg)
    {
        if (msg is null) return;
        var win = new Views.CreateTaskFromMessageWindow(msg, _collaborationService)
        {
            Owner = WpfApplication.Current?.MainWindow
        };
        if (win.ShowDialog() == true)
        {
            System.Windows.MessageBox.Show(
                "Tarefa criada e adicionada em Minhas tarefas.",
                "MemoDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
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
    private void ToggleAttachMenu() => IsAttachMenuOpen = !IsAttachMenuOpen;

    [RelayCommand]
    private void ToggleSearchBar() => IsSearchBarOpen = !IsSearchBarOpen;

    [RelayCommand]
    private void ToggleHeaderMenu() => IsHeaderMenuOpen = !IsHeaderMenuOpen;

    [RelayCommand]
    private void ToggleContactsManager() => ShowContactsManager = !ShowContactsManager;

    [RelayCommand]
    private void ToggleMembersPanel() => ShowMembersPanel = !ShowMembersPanel;

    [RelayCommand]
    private async Task RemoveGroupMemberAsync(ChatConversationMember? member)
    {
        if (member is null || SelectedConversation is null || member.PeerId == _messenger.LocalPeerId) return;
        await _messenger.RotateGroupKeyAndRemoveMemberAsync(SelectedConversation.Id, member.PeerId);
        await LoadConversationMessagesAsync(SelectedConversation);
    }

    [RelayCommand]
    private async Task ForwardMessageAsync(ChatMessage? msg)
    {
        if (msg is null || SelectedConversation is null) return;
        var target = Conversations.FirstOrDefault(c => c.Id != SelectedConversation.Id);
        if (target is null)
        {
            System.Windows.MessageBox.Show(
                "Não há outra conversa disponível para encaminhar.",
                "Encaminhar — MemoDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
        await _messenger.SendTextMessageAsync(target.Id, $"↪ Encaminhada de {msg.SenderName}:\n{msg.TextContent}");
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task CreateGroupAsync()
    {
        var name = NewGroupName.Trim();
        var members = GroupPeerChoices.Where(p => p.IsSelected).Select(p => p.Peer).ToList();
        if (string.IsNullOrEmpty(name) || members.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "Informe o nome do grupo/canal e selecione pelo menos um usuário online.",
                "Novo grupo ou canal — MemoDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var convType = NewGroupIsChannel ? ConversationType.Channel : ConversationType.Group;
        var dept = NewGroupIsChannel ? NewGroupDepartment.Trim() : null;
        var group = await _messenger.CreateGroupAsync(name, members, convType, dept);

        NewGroupName = string.Empty;
        NewGroupIsChannel = false;
        IsCreatingGroup = false;
        SidebarFilter = "Todas";
        await RefreshConversationsAsync();
        SelectedConversation = Conversations.FirstOrDefault(c => c.Id == group.Id) ?? group;
    }

    [RelayCommand]
    private async Task ToggleFavoriteConversationAsync()
    {
        if (SelectedConversation is null) return;
        SelectedConversation.IsFavorite = !SelectedConversation.IsFavorite;
        await _chatRepo.UpdateConversationAsync(SelectedConversation);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task ToggleMuteConversationAsync()
    {
        if (SelectedConversation is null) return;
        SelectedConversation.IsMuted = !SelectedConversation.IsMuted;
        await _chatRepo.UpdateConversationAsync(SelectedConversation);
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task ToggleArchiveConversationAsync(ChatConversation? target = null)
    {
        var conv = target ?? SelectedConversation;
        if (conv is null) return;
        conv.IsArchived = !conv.IsArchived;
        await _chatRepo.UpdateConversationAsync(conv);
        if (conv.IsArchived && SelectedConversation?.Id == conv.Id)
            SelectedConversation = null;
        await RefreshConversationsAsync();
    }

    [RelayCommand]
    private async Task VerifyContactAsync(ChatContact? contact)
    {
        if (contact is null) return;
        await _contactService.SetTrustStatusAsync(contact.PeerId, ContactTrustStatus.Trusted);
        await RefreshContactsAsync();
        RefreshPeers();
    }

    [RelayCommand]
    private async Task BlockContactAsync(ChatContact? contact)
    {
        if (contact is null) return;
        var next = contact.TrustStatus == ContactTrustStatus.Blocked
            ? ContactTrustStatus.Trusted
            : ContactTrustStatus.Blocked;
        await _contactService.SetTrustStatusAsync(contact.PeerId, next);
        await RefreshContactsAsync();
        RefreshPeers();
    }

    [RelayCommand]
    private async Task RemoveContactAsync(ChatContact? contact)
    {
        if (contact is null) return;
        await _contactService.RemoveContactAsync(contact.PeerId);
        await RefreshContactsAsync();
        RefreshPeers();
    }

    [RelayCommand]
    private void DismissSecurityAlert()
    {
        SecurityAlertBanner = null;
        OnPropertyChanged(nameof(HasSecurityAlert));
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
