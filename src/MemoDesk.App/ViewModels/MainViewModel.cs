using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MemoDesk.App.Services;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using MemoDesk.Network;
using WpfApplication = System.Windows.Application;

namespace MemoDesk.App.ViewModels;

public enum NavSection
{
    Overview,
    AllNotes,
    Tasks,
    Checklists,
    Favorites,
    Archived,
    Shared,
    Messenger,
    Reminders,
    Category,
    Settings
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IMemoRepository _memoRepo;
    private readonly ICategoryRepository _categoryRepo;
    private readonly IReminderRepository _reminderRepo;
    private readonly ISettingsService _settingsService;
    private readonly IBackupService _backupService;
    private readonly ILocalShareServer _shareServer;
    private readonly IUpdateService _updateService;
    private readonly IWidgetManagerService _widgetManager;
    private readonly INoteSyncBus _syncBus;
    private readonly ThemeService _themeService;
    private readonly StartupService _startupService;
    private readonly IAppPaths _paths;
    private readonly IP2pMessengerService _p2pMessenger;

    [ObservableProperty] private NavSection _currentSection = NavSection.Overview;
    [ObservableProperty] private Guid? _selectedCategoryFilterId;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private int _selectedTypeFilterIndex; // 0=Todos, 1=Notas, 2=Checklists, 3=Tarefas
    [ObservableProperty] private int _selectedStatusFilterIndex; // 0=Ativas, 1=Fixadas no desktop, 2=Concluídas
    [ObservableProperty] private bool _sortByCreatedDesc;
    [ObservableProperty] private bool _isListView;

    // KPIs
    [ObservableProperty] private int _pendingTasksCount;
    [ObservableProperty] private int _completedTasksCount;
    [ObservableProperty] private int _openWidgetsCount;
    [ObservableProperty] private int _totalActiveNotesCount;
    [ObservableProperty] private int _checklistsCount;
    [ObservableProperty] private int _favoritesCount;
    [ObservableProperty] private int _archivedCount;
    [ObservableProperty] private int _sharedCount;
    [ObservableProperty] private int _activeRemindersCount;
    [ObservableProperty] private string _itemsCountLabel = "Exibindo 0 itens";

    // Reminders
    [ObservableProperty] private string _newReminderTitle = string.Empty;
    [ObservableProperty] private string _newReminderDescription = string.Empty;
    [ObservableProperty] private DateTime _newReminderDate = DateTime.Today;
    [ObservableProperty] private string _newReminderTime = DateTime.Now.AddMinutes(15).ToString("HH:mm");
    [ObservableProperty] private ReminderRecurrence _newReminderRecurrence = ReminderRecurrence.None;
    [ObservableProperty] private bool _showCompletedReminders = true;

    public IReadOnlyList<RecurrenceChoice> RecurrenceChoices { get; } =
    [
        new(ReminderRecurrence.None, "Uma vez"),
        new(ReminderRecurrence.Daily, "Diário"),
        new(ReminderRecurrence.Weekly, "Semanal"),
        new(ReminderRecurrence.Monthly, "Mensal")
    ];

    // Settings
    [ObservableProperty] private string _userName = string.Empty;
    [ObservableProperty] private string? _userAvatarBase64;
    [ObservableProperty] private UserPresenceStatus _currentPresence = UserPresenceStatus.Online;
    [ObservableProperty] private ThemePreference _themePreference;

    public IReadOnlyList<PresenceChoice> PresenceChoices { get; } =
    [
        new(UserPresenceStatus.Online, "Online", "#15803D"),
        new(UserPresenceStatus.Away, "Ausente", "#B45309"),
        new(UserPresenceStatus.Busy, "Ocupado", "#BA1A1A")
    ];

    public IReadOnlyList<StartupModeChoice> StartupModeChoices { get; } =
    [
        new(StartupWindowMode.Normal, "Janela normal"),
        new(StartupWindowMode.Minimized, "Minimizado na barra"),
        new(StartupWindowMode.Maximized, "Maximizado"),
        new(StartupWindowMode.Tray, "Oculto na bandeja")
    ];

    public IReadOnlyList<UpdateIntervalChoice> UpdateIntervalChoices { get; } =
    [
        new(1, "A cada 1 hora"),
        new(3, "A cada 3 horas"),
        new(6, "A cada 6 horas"),
        new(12, "A cada 12 horas"),
        new(24, "A cada 24 horas (1 dia)"),
        new(72, "A cada 3 dias"),
        new(168, "A cada 7 dias")
    ];

    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private StartupWindowMode _startupWindowMode = StartupWindowMode.Normal;
    [ObservableProperty] private bool _autoCheckUpdates = true;
    [ObservableProperty] private int _updateCheckIntervalHours = 24;
    [ObservableProperty] private bool _minimizeToTrayOnClose;
    [ObservableProperty] private bool _enableDeadlineNotifications;
    [ObservableProperty] private bool _quietHoursEnabled;
    [ObservableProperty] private string _quietHoursStart = "22:00";
    [ObservableProperty] private string _quietHoursEnd = "08:00";
    [ObservableProperty] private bool _hideMessagePreviewInNotifications;
    [ObservableProperty] private string _hotkeyNewNote = "Ctrl+Alt+N";
    [ObservableProperty] private string _hotkeyNewChecklist = "Ctrl+Alt+C";
    [ObservableProperty] private string _hotkeyToggleWidgets = "Ctrl+Shift+M";
    [ObservableProperty] private int _localSharePort = 5085;
    [ObservableProperty] private string _lastBackupLabel = "Nenhum backup registrado";
    [ObservableProperty] private string _dataFolderPath = string.Empty;
    [ObservableProperty] private string _updateStatusMessage = "Versão atual instalada";
    [ObservableProperty] private bool _isUpdating;
    [ObservableProperty] private double _updateDownloadProgress;
    [ObservableProperty] private string _newCategoryName = string.Empty;
    [ObservableProperty] private string _shareServerStatusText = "Servidor local inativo";

    public ObservableCollection<MemoItem> Items { get; } = [];
    public ObservableCollection<Reminder> Reminders { get; } = [];
    public ObservableCollection<CategoryItemViewModel> Categories { get; } = [];
    public ObservableCollection<CategoryChoice> CategoryChoices { get; } = [];
    public ObservableCollection<ConnectedPeerInfo> ConnectedPeers { get; } = [];

    public bool IsSettingsView => CurrentSection == NavSection.Settings;
    public bool IsSharedView => CurrentSection == NavSection.Shared;
    public bool IsMessengerView => CurrentSection == NavSection.Messenger;
    public bool IsRemindersView => CurrentSection == NavSection.Reminders;
    public bool IsContentListView => !IsSettingsView && !IsMessengerView && !IsRemindersView;
    public string AppVersion => _updateService.CurrentVersion;

    public MessengerViewModel Messenger { get; }

    public MainViewModel(
        IMemoRepository memoRepo,
        ICategoryRepository categoryRepo,
        IReminderRepository reminderRepo,
        ISettingsService settingsService,
        IBackupService backupService,
        ILocalShareServer shareServer,
        IUpdateService updateService,
        IWidgetManagerService widgetManager,
        INoteSyncBus syncBus,
        ThemeService themeService,
        StartupService startupService,
        IAppPaths paths,
        IP2pMessengerService p2pMessenger,
        MessengerViewModel messenger)
    {
        _memoRepo = memoRepo;
        _categoryRepo = categoryRepo;
        _reminderRepo = reminderRepo;
        _settingsService = settingsService;
        _backupService = backupService;
        _shareServer = shareServer;
        _updateService = updateService;
        _widgetManager = widgetManager;
        _syncBus = syncBus;
        _themeService = themeService;
        _startupService = startupService;
        _paths = paths;
        _p2pMessenger = p2pMessenger;
        Messenger = messenger;

        _syncBus.NoteChanged += (_, _) =>
            WpfApplication.Current?.Dispatcher.InvokeAsync(() => RefreshDataAsync());
    }

    public async Task InitializeAsync()
    {
        var s = _settingsService.Current;
        UserName = s.UserName;
        UserAvatarBase64 = s.UserAvatarBase64;
        CurrentPresence = _p2pMessenger.CurrentPresence;
        ThemePreference = s.Theme;
        StartWithWindows = s.StartWithWindows;
        StartupWindowMode = s.StartupWindowMode;
        AutoCheckUpdates = s.AutoCheckUpdates;
        UpdateCheckIntervalHours = Math.Clamp(s.UpdateCheckIntervalHours, 1, 168);
        MinimizeToTrayOnClose = s.MinimizeToTrayOnClose;
        EnableDeadlineNotifications = s.EnableDeadlineNotifications;
        QuietHoursEnabled = s.QuietHoursEnabled;
        QuietHoursStart = s.QuietHoursStart;
        QuietHoursEnd = s.QuietHoursEnd;
        HideMessagePreviewInNotifications = s.HideMessagePreviewInNotifications;
        HotkeyNewNote = s.HotkeyNewNote;
        HotkeyNewChecklist = s.HotkeyNewChecklist;
        HotkeyToggleWidgets = s.HotkeyToggleWidgets;
        LocalSharePort = s.LocalSharePort;
        DataFolderPath = _paths.RootDirectory;
        LastBackupLabel = s.LastBackupAtUtc.HasValue
            ? $"Último backup: {s.LastBackupAtUtc.Value.ToLocalTime():dd/MM/yyyy HH:mm}"
            : "Nenhum backup registrado ainda";

        await RefreshDataAsync();
        await Messenger.InitializeAsync();
    }

    partial void OnCurrentPresenceChanged(UserPresenceStatus value)
    {
        if (value == UserPresenceStatus.Offline)
        {
            CurrentPresence = UserPresenceStatus.Online;
            return;
        }
        _p2pMessenger.SetPresence(value);
    }

    [RelayCommand]
    private async Task ChangeProfilePhotoAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Escolher foto de perfil",
            Filter = "Imagens (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dialog.ShowDialog() != true) return;

        using var src = System.Drawing.Image.FromFile(dialog.FileName);
        using var resized = new System.Drawing.Bitmap(96, 96);
        using (var g = System.Drawing.Graphics.FromImage(resized))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, 0, 0, 96, 96);
        }
        using var ms = new MemoryStream();
        resized.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        UserAvatarBase64 = Convert.ToBase64String(ms.ToArray());

        var s = _settingsService.Current;
        s.UserAvatarBase64 = UserAvatarBase64;
        await _settingsService.SaveAsync(s);
    }

    partial void OnSearchTextChanged(string value) => _ = RefreshItemsAsync();
    partial void OnSelectedTypeFilterIndexChanged(int value) => _ = RefreshItemsAsync();
    partial void OnSelectedStatusFilterIndexChanged(int value) => _ = RefreshItemsAsync();
    partial void OnSortByCreatedDescChanged(bool value) => _ = RefreshItemsAsync();

    [RelayCommand]
    public async Task RefreshDataAsync()
    {
        await RefreshStatsAndCategoriesAsync();
        await RefreshItemsAsync();
        await RefreshRemindersAsync();
        RefreshShareStatus();
    }

    partial void OnShowCompletedRemindersChanged(bool value) => _ = RefreshRemindersAsync();

    [RelayCommand]
    public async Task RefreshRemindersAsync()
    {
        var list = await _reminderRepo.GetAllAsync(ShowCompletedReminders);
        Reminders.Clear();
        foreach (var r in list)
            Reminders.Add(r);

        ActiveRemindersCount = await _reminderRepo.GetActiveCountAsync();
    }

    [RelayCommand]
    private void SetReminderPreset(string preset)
    {
        var target = preset switch
        {
            "15m" => DateTime.Now.AddMinutes(15),
            "1h" => DateTime.Now.AddHours(1),
            "tomorrow" => DateTime.Today.AddDays(1).AddHours(9),
            _ => DateTime.Now.AddMinutes(15)
        };
        NewReminderDate = target.Date;
        NewReminderTime = target.ToString("HH:mm");
    }

    [RelayCommand]
    private async Task CreateReminderAsync()
    {
        var title = NewReminderTitle.Trim();
        if (string.IsNullOrEmpty(title))
        {
            Views.AppDialog.ShowInfo("Informe o título do lembrete.", "Lembretes — MemoDesk");
            return;
        }

        if (!TimeSpan.TryParse(NewReminderTime.Trim(), out var timeOfDay) ||
            timeOfDay < TimeSpan.Zero || timeOfDay >= TimeSpan.FromDays(1))
        {
            Views.AppDialog.ShowWarning(
                "Informe um horário válido no formato HH:mm (ex.: 14:30).",
                "Lembretes — MemoDesk");
            return;
        }

        var localAt = DateTime.SpecifyKind(NewReminderDate.Date.Add(timeOfDay), DateTimeKind.Local);
        await _reminderRepo.CreateAsync(new Reminder
        {
            Title = title,
            Description = NewReminderDescription.Trim(),
            RemindAtUtc = localAt.ToUniversalTime(),
            Recurrence = NewReminderRecurrence
        });

        NewReminderTitle = string.Empty;
        NewReminderDescription = string.Empty;
        NewReminderRecurrence = ReminderRecurrence.None;
        await RefreshRemindersAsync();
    }

    [RelayCommand]
    private async Task CompleteReminderAsync(Reminder? reminder)
    {
        if (reminder is null) return;

        if (!reminder.IsCompleted && reminder.Recurrence != ReminderRecurrence.None)
        {
            var nextLocal = reminder.Recurrence switch
            {
                ReminderRecurrence.Daily => reminder.RemindAtLocal.AddDays(1),
                ReminderRecurrence.Weekly => reminder.RemindAtLocal.AddDays(7),
                ReminderRecurrence.Monthly => reminder.RemindAtLocal.AddMonths(1),
                _ => reminder.RemindAtLocal
            };
            reminder.RemindAtUtc = DateTime.SpecifyKind(nextLocal, DateTimeKind.Local).ToUniversalTime();
            reminder.LastTriggeredAtUtc = null;
            reminder.IsCompleted = false;
            reminder.CompletedAtUtc = null;
        }
        else
        {
            reminder.IsCompleted = !reminder.IsCompleted;
            reminder.CompletedAtUtc = reminder.IsCompleted ? DateTime.UtcNow : null;
        }

        await _reminderRepo.UpdateAsync(reminder);
        await RefreshRemindersAsync();
    }

    [RelayCommand]
    private async Task SnoozeReminderAsync(Reminder? reminder)
    {
        if (reminder is null) return;
        reminder.IsCompleted = false;
        reminder.CompletedAtUtc = null;
        reminder.LastTriggeredAtUtc = null;
        reminder.RemindAtUtc = DateTime.UtcNow.AddMinutes(10);
        await _reminderRepo.UpdateAsync(reminder);
        await RefreshRemindersAsync();
    }

    [RelayCommand]
    private async Task DeleteReminderAsync(Reminder? reminder)
    {
        if (reminder is null) return;
        if (!Views.AppDialog.Confirm(
                $"Deseja excluir o lembrete \"{reminder.Title}\"?",
                "Excluir lembrete — MemoDesk"))
            return;

        await _reminderRepo.DeleteAsync(reminder.Id);
        await RefreshRemindersAsync();
    }

    private async Task RefreshStatsAndCategoriesAsync()
    {
        var stats = await _memoRepo.GetDashboardStatsAsync();
        TotalActiveNotesCount = stats.TotalActiveNotes;
        PendingTasksCount = stats.PendingTasksCount;
        CompletedTasksCount = stats.CompletedTasksCount;
        OpenWidgetsCount = stats.OpenWidgetsCount;
        ChecklistsCount = stats.ChecklistsCount;
        FavoritesCount = stats.FavoritesCount;
        ArchivedCount = stats.ArchivedCount;
        SharedCount = stats.SharedCount;

        var cats = await _categoryRepo.GetAllAsync();
        var counts = await _categoryRepo.GetActiveCountsAsync();
        Categories.Clear();
        CategoryChoices.Clear();
        CategoryChoices.Add(new CategoryChoice(null, "Sem categoria"));
        foreach (var cat in cats)
        {
            counts.TryGetValue(cat.Id, out var cnt);
            Categories.Add(new CategoryItemViewModel(cat.Id, cat.Name, cat.ColorHex, cnt));
            CategoryChoices.Add(new CategoryChoice(cat.Id, cat.Name));
        }
    }

    private async Task RefreshItemsAsync()
    {
        if (CurrentSection == NavSection.Settings) return;

        var filter = BuildFilter();
        var list = await _memoRepo.QueryAsync(filter);

        Items.Clear();
        foreach (var item in list)
            Items.Add(item);

        ItemsCountLabel = $"Exibindo {Items.Count} de {TotalActiveNotesCount} itens";
    }

    private MemoQueryFilter BuildFilter()
    {
        MemoItemType? typeFilter = CurrentSection switch
        {
            NavSection.Tasks => MemoItemType.Task,
            NavSection.Checklists => MemoItemType.Checklist,
            _ => SelectedTypeFilterIndex switch
            {
                1 => MemoItemType.Note,
                2 => MemoItemType.Checklist,
                3 => MemoItemType.Task,
                _ => null
            }
        };

        bool? archived = CurrentSection == NavSection.Archived ? true : false;
        bool? favorite = CurrentSection == NavSection.Favorites ? true : null;
        bool? shared = CurrentSection == NavSection.Shared ? true : null;
        Guid? catId = CurrentSection == NavSection.Category
            ? SelectedCategoryFilterId
            : null;

        bool? widgetOpen = SelectedStatusFilterIndex == 1 ? true : null;
        MemoTaskStatus? taskStatus = SelectedStatusFilterIndex == 2 ? MemoTaskStatus.Completed : null;

        return new MemoQueryFilter
        {
            SearchText = SearchText,
            Type = typeFilter,
            CategoryId = catId,
            IsFavorite = favorite,
            IsArchived = archived,
            IsDeleted = false,
            IsWidgetOpen = widgetOpen,
            IsShared = shared,
            TaskStatus = taskStatus,
            SortByCreatedDesc = SortByCreatedDesc
        };
    }

    [RelayCommand]
    private async Task NavigateAsync(string sectionName)
    {
        if (Enum.TryParse<NavSection>(sectionName, out var sec))
        {
            CurrentSection = sec;
            SelectedCategoryFilterId = null;
            OnPropertyChanged(nameof(IsSettingsView));
            OnPropertyChanged(nameof(IsSharedView));
            OnPropertyChanged(nameof(IsMessengerView));
            OnPropertyChanged(nameof(IsRemindersView));
            OnPropertyChanged(nameof(IsContentListView));
            if (sec == NavSection.Messenger)
                await Messenger.RefreshShareableNotesAsync();
            await RefreshDataAsync();
        }
    }

    [RelayCommand]
    private async Task SelectCategoryAsync(Guid categoryId)
    {
        CurrentSection = NavSection.Category;
        SelectedCategoryFilterId = categoryId;
        OnPropertyChanged(nameof(IsSettingsView));
        OnPropertyChanged(nameof(IsSharedView));
        OnPropertyChanged(nameof(IsMessengerView));
        OnPropertyChanged(nameof(IsRemindersView));
        OnPropertyChanged(nameof(IsContentListView));
        await RefreshItemsAsync();
    }

    [RelayCommand]
    public async Task CreateQuickNoteAsync()
    {
        var scheme = NoteColorPalette.GetScheme(NoteColorPreset.Yellow);
        var created = await _memoRepo.CreateAsync(new MemoItem
        {
            Type = MemoItemType.Note,
            Title = "Nova nota",
            ColorPreset = scheme.Preset,
            BackgroundHex = scheme.BackgroundHex,
            HeaderHex = scheme.HeaderHex,
            TextHex = scheme.TextHex,
            IsWidgetOpen = true
        });
        _syncBus.Publish(created.Id, NoteChangeKind.Created);
        await _widgetManager.OpenOrFocusWidgetAsync(created.Id);
    }

    [RelayCommand]
    public async Task CreateChecklistAsync()
    {
        var scheme = NoteColorPalette.GetScheme(NoteColorPreset.Green);
        var created = await _memoRepo.CreateAsync(new MemoItem
        {
            Type = MemoItemType.Checklist,
            Title = "Novo checklist",
            ColorPreset = scheme.Preset,
            BackgroundHex = scheme.BackgroundHex,
            HeaderHex = scheme.HeaderHex,
            TextHex = scheme.TextHex,
            IsWidgetOpen = true,
            ChecklistItems =
            [
                new ChecklistItem { Text = "Primeiro item", SortOrder = 1 }
            ]
        });
        _syncBus.Publish(created.Id, NoteChangeKind.Created);
        await _widgetManager.OpenOrFocusWidgetAsync(created.Id);
    }

    [RelayCommand]
    public async Task CreateTaskAsync()
    {
        var scheme = NoteColorPalette.GetScheme(NoteColorPreset.Blue);
        var created = await _memoRepo.CreateAsync(new MemoItem
        {
            Type = MemoItemType.Task,
            Title = "Nova tarefa",
            Priority = TaskPriority.Normal,
            TaskStatus = MemoTaskStatus.Pending,
            DueDateUtc = DateTime.UtcNow.AddDays(1),
            ColorPreset = scheme.Preset,
            BackgroundHex = scheme.BackgroundHex,
            HeaderHex = scheme.HeaderHex,
            TextHex = scheme.TextHex
        });
        _syncBus.Publish(created.Id, NoteChangeKind.Created);
        _widgetManager.OpenFullEditor(created.Id);
    }

    [RelayCommand]
    private async Task OpenAsWidgetAsync(MemoItem? item)
    {
        if (item is null) return;
        await _widgetManager.OpenOrFocusWidgetAsync(item.Id);
    }

    [RelayCommand]
    private void OpenInEditor(MemoItem? item)
    {
        if (item is null) return;
        _widgetManager.OpenFullEditor(item.Id);
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(MemoItem? item)
    {
        if (item is null) return;
        item.IsFavorite = !item.IsFavorite;
        await _memoRepo.UpdateAsync(item, checkConcurrency: false);
        _syncBus.Publish(item.Id, NoteChangeKind.Updated);
    }

    public async Task ChangeItemCategoryAsync(MemoItem item, Guid? categoryId)
    {
        if (item.CategoryId == categoryId) return;
        item.CategoryId = categoryId;
        await _memoRepo.UpdateAsync(item, checkConcurrency: false);
        _syncBus.Publish(item.Id, NoteChangeKind.Updated);
    }

    [RelayCommand]
    private async Task ToggleArchiveAsync(MemoItem? item)
    {
        if (item is null) return;
        item.IsArchived = !item.IsArchived;
        if (item.IsArchived) item.IsWidgetOpen = false;
        await _memoRepo.UpdateAsync(item, checkConcurrency: false);
        if (item.IsArchived) await _widgetManager.CloseWidgetAsync(item.Id);
        _syncBus.Publish(item.Id, NoteChangeKind.Updated);
    }

    [RelayCommand]
    private async Task CompleteTaskAsync(MemoItem? item)
    {
        if (item is null) return;
        item.TaskStatus = MemoTaskStatus.Completed;
        item.CompletedAtUtc = DateTime.UtcNow;
        await _memoRepo.UpdateAsync(item, checkConcurrency: false);
        _syncBus.Publish(item.Id, NoteChangeKind.Updated);
    }

    [RelayCommand]
    private async Task DeleteItemAsync(MemoItem? item)
    {
        if (item is null) return;
        if (!Views.AppDialog.Confirm(
                $"Deseja excluir \"{item.Title}\"?",
                "Confirmar exclusão — MemoDesk"))
            return;

        await _widgetManager.CloseWidgetAsync(item.Id);
        await _memoRepo.SoftDeleteAsync(item.Id);
        _syncBus.Publish(item.Id, NoteChangeKind.Deleted);
    }

    [RelayCommand]
    private async Task AddCategoryAsync()
    {
        var name = NewCategoryName.Trim();
        if (string.IsNullOrEmpty(name)) return;
        await _categoryRepo.CreateAsync(new Category
        {
            Name = name,
            ColorHex = "#DDD6FE",
            SortOrder = Categories.Count + 1
        });
        NewCategoryName = string.Empty;
        await RefreshStatsAndCategoriesAsync();
    }

    [RelayCommand]
    private async Task DeleteCategoryAsync(CategoryItemViewModel? cat)
    {
        if (cat is null) return;

        var count = await _categoryRepo.CountItemsByCategoryAsync(cat.Id);
        if (count == 0)
        {
            if (!Views.AppDialog.Confirm(
                    $"Deseja excluir a categoria \"{cat.Name}\"?",
                    "Excluir categoria — MemoDesk"))
                return;

            await _categoryRepo.DeleteAsync(cat.Id);
        }
        else
        {
            var allCats = await _categoryRepo.GetAllAsync();
            var others = allCats.Where(c => c.Id != cat.Id).ToList();
            var win = new Views.DeleteCategoryWindow(cat.Name, count, others)
            {
                Owner = System.Windows.Application.Current?.MainWindow
            };
            if (win.ShowDialog() != true) return;

            await _categoryRepo.DeleteAndReassignAsync(cat.Id, win.TargetCategoryId);
        }

        if (SelectedCategoryFilterId == cat.Id)
            SelectedCategoryFilterId = null;

        await RefreshStatsAndCategoriesAsync();
        await RefreshItemsAsync();
    }

    [RelayCommand]
    private async Task SetThemeAsync(ThemePreference pref)
    {
        ThemePreference = pref;
        _themeService.ApplyTheme(pref);
        await SaveSettingsAsync();
    }

    [RelayCommand]
    private async Task ToggleQuickThemeAsync()
    {
        var next = _themeService.IsDarkActive ? ThemePreference.Light : ThemePreference.Dark;
        await SetThemeAsync(next);
    }

    [RelayCommand]
    public async Task SaveSettingsAsync()
    {
        var s = _settingsService.Current;
        s.UserName = string.IsNullOrWhiteSpace(UserName) ? Environment.UserName : UserName.Trim();
        s.Theme = ThemePreference;
        s.StartWithWindows = StartWithWindows;
        s.StartupWindowMode = StartupWindowMode;
        s.AutoCheckUpdates = AutoCheckUpdates;
        s.UpdateCheckIntervalHours = Math.Clamp(UpdateCheckIntervalHours, 1, 168);
        s.MinimizeToTrayOnClose = MinimizeToTrayOnClose;
        s.EnableDeadlineNotifications = EnableDeadlineNotifications;
        s.QuietHoursEnabled = QuietHoursEnabled;
        s.QuietHoursStart = QuietHoursStart;
        s.QuietHoursEnd = QuietHoursEnd;
        s.HideMessagePreviewInNotifications = HideMessagePreviewInNotifications;
        s.HotkeyNewNote = HotkeyNewNote;
        s.HotkeyNewChecklist = HotkeyNewChecklist;
        s.HotkeyToggleWidgets = HotkeyToggleWidgets;
        s.LocalSharePort = LocalSharePort;
        await _settingsService.SaveAsync(s);
        _startupService.SetStartWithWindows(StartWithWindows);
    }

    [RelayCommand]
    private async Task BackupNowAsync()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Salvar backup do MemoDesk",
            InitialDirectory = _paths.BackupsDirectory,
            FileName = $"memodesk-backup-{DateTime.Now:yyyyMMdd-HHmm}.db",
            DefaultExt = ".db",
            Filter = "Backup SQLite (*.db)|*.db"
        };

        if (dialog.ShowDialog() != true) return;

        var path = await _backupService.CreateBackupToAsync(dialog.FileName);
        LastBackupLabel = $"Último backup: {DateTime.Now:dd/MM/yyyy HH:mm}";
        Views.AppDialog.ShowInfo(
            $"Backup criado com sucesso em:\n{path}",
            "Backup — MemoDesk");
    }

    [RelayCommand]
    private async Task RestoreBackupAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecionar arquivo de backup",
            InitialDirectory = _paths.BackupsDirectory,
            Filter = "Banco SQLite (*.db)|*.db"
        };
        if (dialog.ShowDialog() != true) return;

        if (!Views.AppDialog.Confirm(
                "Restaurar este backup substituirá os dados atuais. Deseja continuar?",
                "Restaurar backup — MemoDesk",
                Views.AppDialogKind.Warning))
            return;

        await _backupService.RestoreBackupAsync(dialog.FileName);
        await RefreshDataAsync();
        await _widgetManager.RestoreOpenWidgetsAsync();
    }

    [RelayCommand]
    private async Task StopSharingNoteAsync(MemoItem? item)
    {
        if (item is null) return;
        item.IsShared = false;
        item.ShareToken = null;
        await _memoRepo.UpdateAsync(item, checkConcurrency: false);
        await _shareServer.EnsureStateAsync();
        _syncBus.Publish(item.Id, NoteChangeKind.ShareStateChanged);
    }

    [RelayCommand]
    private async Task OpenWhatsNewAsync()
    {
        var changelogPath = Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md");
        if (!File.Exists(changelogPath)) return;

        var md = await File.ReadAllTextAsync(changelogPath);
        var entries = Updater.ChangelogParser.ParseAll(md);
        if (entries.Count > 0)
        {
            var win = new Views.WhatsNewWindow(entries, AppVersion);
            win.Show();
        }
    }

    [RelayCommand]
    private async Task CheckUpdatesAsync()
    {
        if (IsUpdating) return;
        UpdateStatusMessage = "Verificando atualizações...";
        var res = await _updateService.CheckForUpdatesAsync();
        if (!res.UpdateAvailable)
        {
            UpdateStatusMessage = $"Você já está na versão mais recente (v{res.CurrentVersion}).";
            return;
        }

        UpdateStatusMessage = $"Nova versão disponível: v{res.LatestVersion}";
        ShowUpdatePrompt(res);
    }

    public void ShowUpdatePrompt(UpdateCheckResult res)
    {
        IsUpdating = true;
        UpdateDownloadProgress = 0;

        var dialog = new Views.UpdateAvailableWindow(res, _updateService, pct =>
        {
            UpdateDownloadProgress = pct;
            UpdateStatusMessage = pct >= 99.9
                ? "Validando integridade SHA-256..."
                : $"Baixando atualização... {pct:0}%";
        });
        dialog.Closed += (_, _) =>
        {
            IsUpdating = false;
            if (UpdateDownloadProgress < 100)
                UpdateStatusMessage = $"Nova versão disponível: v{res.LatestVersion}";
        };
        dialog.ShowDialog();
    }

    private void RefreshShareStatus()
    {
        ShareServerStatusText = _shareServer.IsRunning
            ? $"Servidor local ativo em http://{_shareServer.LocalIpAddress}:{_shareServer.Port}"
            : "Servidor local inativo (nenhuma nota compartilhada)";

        ConnectedPeers.Clear();
        foreach (var peer in _shareServer.GetConnectedPeers())
            ConnectedPeers.Add(peer);
    }
}

public sealed record CategoryItemViewModel(Guid Id, string Name, string ColorHex, int Count);
public sealed record PresenceChoice(UserPresenceStatus Status, string Label, string ColorHex);
public sealed record StartupModeChoice(StartupWindowMode Mode, string Label);
public sealed record UpdateIntervalChoice(int Hours, string Label);
public sealed record RecurrenceChoice(ReminderRecurrence Value, string Label);
