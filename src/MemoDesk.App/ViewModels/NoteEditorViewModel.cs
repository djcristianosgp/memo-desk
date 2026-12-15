using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MemoDesk.App.Services;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Exceptions;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using MemoDesk.Network;
using WpfApplication = System.Windows.Application;

namespace MemoDesk.App.ViewModels;

public sealed record CategoryChoice(Guid? Id, string Name);

public sealed partial class NoteEditorViewModel : ObservableObject, IDisposable
{
    private readonly IMemoRepository _repo;
    private readonly ICategoryRepository _categoryRepo;
    private readonly IAttachmentService _attachments;
    private readonly ILocalShareServer _shareServer;
    private readonly INoteSyncBus _syncBus;
    private readonly IWidgetManagerService _widgetManager;
    private readonly ThemeService _themeService;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private CancellationTokenSource? _debounceCts;
    private bool _suppressAutoSave;

    public MemoItem Model { get; private set; }

    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _plainTextContent = string.Empty;
    [ObservableProperty] private string _richContent = string.Empty;
    [ObservableProperty] private Guid? _categoryId;
    [ObservableProperty] private string _tags = string.Empty;
    [ObservableProperty] private MemoItemType _itemType;
    [ObservableProperty] private NoteColorPreset _colorPreset;
    [ObservableProperty] private string _backgroundHex = "#FEF9C3";
    [ObservableProperty] private string _headerHex = "#FEF08A";
    [ObservableProperty] private string _textHex = "#422006";
    [ObservableProperty] private string _fontFamily = "Inter";
    [ObservableProperty] private double _fontSize = 14.0;
    [ObservableProperty] private double _widgetOpacity = 0.95;
    [ObservableProperty] private bool _isAlwaysOnTop;
    [ObservableProperty] private bool _isCollapsed;
    [ObservableProperty] private bool _collapseOnFocusLoss;
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private bool _isPinned;
    [ObservableProperty] private bool _isArchived;
    [ObservableProperty] private TaskPriority _priority;
    [ObservableProperty] private MemoTaskStatus _taskStatus;
    [ObservableProperty] private DateTime? _dueDate;
    [ObservableProperty] private bool _isShared;
    [ObservableProperty] private ShareAccessMode _shareMode;
    [ObservableProperty] private string _shareUrl = string.Empty;
    [ObservableProperty] private string _newChecklistItemText = string.Empty;
    [ObservableProperty] private string _savingStatusText = "Salvo";
    [ObservableProperty] private double _widgetWidth = 340;
    [ObservableProperty] private double _widgetHeight = 380;

    public ObservableCollection<ChecklistItem> ChecklistItems { get; } = [];
    public ObservableCollection<MemoAttachment> Attachments { get; } = [];
    public ObservableCollection<CategoryChoice> Categories { get; } = [];

    public int CompletedCount => ChecklistItems.Count(c => c.IsCompleted);
    public int TotalCount => ChecklistItems.Count;
    public double ProgressPercent => TotalCount == 0 ? 0 : Math.Round((double)CompletedCount / TotalCount * 100.0, 0);
    public string ProgressLabel => $"{CompletedCount} de {TotalCount} ({ProgressPercent:0}%)";
    public bool HasChecklist => ItemType == MemoItemType.Checklist || ChecklistItems.Count > 0;
    public bool IsTask => ItemType == MemoItemType.Task;
    public bool IsDarkTheme => _themeService.IsDarkActive;

    public string EffectiveBodyBackgroundHex => IsDarkTheme ? "#23252C" : BackgroundHex;
    public string EffectiveBodyTextHex => IsDarkTheme ? "#E4E1EB" : TextHex;

    public NoteEditorViewModel(
        MemoItem item,
        IMemoRepository repo,
        ICategoryRepository categoryRepo,
        IAttachmentService attachments,
        ILocalShareServer shareServer,
        INoteSyncBus syncBus,
        IWidgetManagerService widgetManager,
        ThemeService themeService)
    {
        Model = item;
        _repo = repo;
        _categoryRepo = categoryRepo;
        _attachments = attachments;
        _shareServer = shareServer;
        _syncBus = syncBus;
        _widgetManager = widgetManager;
        _themeService = themeService;

        LoadFromModel(item);
        _ = LoadCategoriesAsync();
        _syncBus.NoteChanged += OnExternalNoteChanged;
        _themeService.ThemeChanged += OnThemeChanged;
    }

    private async Task LoadCategoriesAsync()
    {
        var cats = await _categoryRepo.GetAllAsync();
        WpfApplication.Current?.Dispatcher.Invoke(() =>
        {
            _suppressAutoSave = true;
            try
            {
                Categories.Clear();
                Categories.Add(new CategoryChoice(null, "Sem categoria"));
                foreach (var c in cats)
                    Categories.Add(new CategoryChoice(c.Id, c.Name));
                OnPropertyChanged(nameof(CategoryId));
            }
            finally
            {
                _suppressAutoSave = false;
            }
        });
    }

    private void OnThemeChanged(object? sender, bool isDark)
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(EffectiveBodyBackgroundHex));
        OnPropertyChanged(nameof(EffectiveBodyTextHex));
    }

    private async void OnExternalNoteChanged(object? sender, NoteChangedEventArgs e)
    {
        if (e.NoteId != Model.Id || e.Source == $"vm:{GetHashCode()}") return;
        var fresh = await _repo.GetByIdAsync(Model.Id);
        if (fresh is null) return;
        WpfApplication.Current?.Dispatcher.Invoke(() => LoadFromModel(fresh));
    }

    public void LoadFromModel(MemoItem item)
    {
        _suppressAutoSave = true;
        try
        {
            Model = item;
            Title = item.Title;
            PlainTextContent = item.PlainTextContent;
            RichContent = item.RichContent;
            CategoryId = item.CategoryId;
            Tags = item.Tags;
            ItemType = item.Type;
            ColorPreset = item.ColorPreset;
            BackgroundHex = item.BackgroundHex;
            HeaderHex = item.HeaderHex;
            TextHex = item.TextHex;
            FontFamily = item.FontFamily;
            FontSize = item.FontSize;
            WidgetOpacity = item.WidgetOpacity;
            IsAlwaysOnTop = item.IsAlwaysOnTop;
            IsCollapsed = item.IsCollapsed;
            CollapseOnFocusLoss = item.CollapseOnFocusLoss;
            IsFavorite = item.IsFavorite;
            IsPinned = item.IsPinned;
            IsArchived = item.IsArchived;
            Priority = item.Priority;
            TaskStatus = item.TaskStatus;
            DueDate = item.DueDateUtc?.ToLocalTime();
            IsShared = item.IsShared;
            ShareMode = item.ShareMode;
            WidgetWidth = item.WidgetWidth;
            WidgetHeight = item.WidgetHeight;
            ShareUrl = item.IsShared && !string.IsNullOrWhiteSpace(item.ShareToken)
                ? _shareServer.BuildShareUrl(item.Id, item.ShareToken)
                : string.Empty;

            ChecklistItems.Clear();
            foreach (var ci in item.ChecklistItems.OrderBy(c => c.SortOrder))
                ChecklistItems.Add(ci);

            Attachments.Clear();
            foreach (var att in item.Attachments)
                Attachments.Add(att);

            NotifyProgressChanged();
            OnPropertyChanged(nameof(EffectiveBodyBackgroundHex));
            OnPropertyChanged(nameof(EffectiveBodyTextHex));
            OnPropertyChanged(nameof(HasChecklist));
            OnPropertyChanged(nameof(IsTask));
        }
        finally
        {
            _suppressAutoSave = false;
        }
    }

    partial void OnTitleChanged(string value) => ScheduleAutoSave();
    partial void OnPlainTextContentChanged(string value) => ScheduleAutoSave();
    partial void OnRichContentChanged(string value) => ScheduleAutoSave();
    partial void OnCategoryIdChanged(Guid? value) => ScheduleAutoSave();
    partial void OnTagsChanged(string value) => ScheduleAutoSave();
    partial void OnFontFamilyChanged(string value) => ScheduleAutoSave();
    partial void OnFontSizeChanged(double value) => ScheduleAutoSave();
    partial void OnWidgetOpacityChanged(double value) => ScheduleAutoSave();
    partial void OnIsAlwaysOnTopChanged(bool value) => ScheduleAutoSave();
    partial void OnIsCollapsedChanged(bool value) => ScheduleAutoSave();
    partial void OnCollapseOnFocusLossChanged(bool value) => ScheduleAutoSave();
    partial void OnIsFavoriteChanged(bool value) => ScheduleAutoSave();
    partial void OnIsPinnedChanged(bool value) => ScheduleAutoSave();
    partial void OnPriorityChanged(TaskPriority value) => ScheduleAutoSave();
    partial void OnTaskStatusChanged(MemoTaskStatus value) => ScheduleAutoSave();
    partial void OnDueDateChanged(DateTime? value) => ScheduleAutoSave();

    public void ScheduleAutoSave()
    {
        if (_suppressAutoSave) return;
        SavingStatusText = "Salvando...";
        _debounceCts?.Cancel();
        _debounceCts = new CancellationTokenSource();
        var token = _debounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(500, token);
                await SaveNowAsync(token);
            }
            catch (OperationCanceledException) { }
        }, token);
    }

    [RelayCommand]
    public async Task SaveNowAsync(CancellationToken ct = default)
    {
        try
        {
            ApplyToModel();
            var updated = await _repo.UpdateAsync(Model, checkConcurrency: true, ct);
            Model = updated;
            WpfApplication.Current?.Dispatcher.Invoke(() =>
                SavingStatusText = $"Salvo às {DateTime.Now:HH:mm}");
            _syncBus.Publish(Model.Id, NoteChangeKind.Updated, $"vm:{GetHashCode()}");
        }
        catch (ConcurrencyConflictException ex)
        {
            WpfApplication.Current?.Dispatcher.Invoke(() =>
            {
                SavingStatusText = "Conflito de edição detectado";
                var result = System.Windows.MessageBox.Show(
                    "Esta nota foi alterada em outro dispositivo na rede local.\n\n" +
                    "Clique em SIM para manter suas alterações locais (sobrescrever) ou NÃO para recarregar a versão da rede.",
                    "Conflito de Edição — MemoDesk",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes && ex.CurrentDatabaseItem is not null)
                {
                    Model.Version = ex.CurrentDatabaseItem.Version;
                    _ = SaveNowAsync(CancellationToken.None);
                }
                else if (ex.CurrentDatabaseItem is not null)
                {
                    LoadFromModel(ex.CurrentDatabaseItem);
                }
            });
        }
        catch
        {
            WpfApplication.Current?.Dispatcher.Invoke(() => SavingStatusText = "Erro ao salvar");
        }
    }

    private void ApplyToModel()
    {
        Model.Title = string.IsNullOrWhiteSpace(Title) ? "Sem título" : Title.Trim();
        Model.PlainTextContent = PlainTextContent;
        Model.RichContent = RichContent;
        Model.CategoryId = CategoryId;
        Model.Tags = Tags;
        Model.Type = ItemType;
        Model.ColorPreset = ColorPreset;
        Model.BackgroundHex = BackgroundHex;
        Model.HeaderHex = HeaderHex;
        Model.TextHex = TextHex;
        Model.FontFamily = FontFamily;
        Model.FontSize = FontSize;
        Model.WidgetOpacity = WidgetOpacity;
        Model.IsAlwaysOnTop = IsAlwaysOnTop;
        Model.IsCollapsed = IsCollapsed;
        Model.CollapseOnFocusLoss = CollapseOnFocusLoss;
        Model.IsFavorite = IsFavorite;
        Model.IsPinned = IsPinned;
        Model.IsArchived = IsArchived;
        Model.Priority = Priority;
        Model.TaskStatus = TaskStatus;
        Model.DueDateUtc = DueDate?.ToUniversalTime();
        Model.CompletedAtUtc = TaskStatus == MemoTaskStatus.Completed ? (Model.CompletedAtUtc ?? DateTime.UtcNow) : null;
        Model.WidgetWidth = WidgetWidth;
        Model.WidgetHeight = WidgetHeight;
        Model.ChecklistItems = ChecklistItems.ToList();
    }

    [RelayCommand]
    private void SetCategory(Guid? categoryId)
    {
        CategoryId = categoryId;
    }

    [RelayCommand]
    private void ApplyColorPreset(NoteColorPreset preset)
    {
        var scheme = NoteColorPalette.GetScheme(preset);
        ColorPreset = scheme.Preset;
        BackgroundHex = scheme.BackgroundHex;
        HeaderHex = scheme.HeaderHex;
        TextHex = scheme.TextHex;
        OnPropertyChanged(nameof(EffectiveBodyBackgroundHex));
        OnPropertyChanged(nameof(EffectiveBodyTextHex));
        ScheduleAutoSave();
    }

    public void ApplyCustomColors(string bgHex, string headerHex, string textHex)
    {
        ColorPreset = NoteColorPreset.Custom;
        BackgroundHex = bgHex;
        HeaderHex = headerHex;
        TextHex = textHex;
        OnPropertyChanged(nameof(EffectiveBodyBackgroundHex));
        OnPropertyChanged(nameof(EffectiveBodyTextHex));
        ScheduleAutoSave();
    }

    [RelayCommand]
    private void ApplyTextColor(string hex)
    {
        TextHex = hex;
        OnPropertyChanged(nameof(EffectiveBodyTextHex));
        ScheduleAutoSave();
    }

    [RelayCommand]
    private void ApplyWidgetSizePreset(WidgetSizePreset preset)
    {
        (WidgetWidth, WidgetHeight) = preset switch
        {
            WidgetSizePreset.Compact => (300, 300),
            WidgetSizePreset.Large => (420, 480),
            _ => (340, 380)
        };
        ScheduleAutoSave();
    }

    [RelayCommand]
    private void AddChecklistItem()
    {
        var text = NewChecklistItemText.Trim();
        if (string.IsNullOrEmpty(text)) return;

        var item = new ChecklistItem
        {
            Id = Guid.NewGuid(),
            MemoItemId = Model.Id,
            Text = text,
            IsCompleted = false,
            SortOrder = ChecklistItems.Count + 1,
            CreatedAtUtc = DateTime.UtcNow
        };

        ChecklistItems.Add(item);
        NewChecklistItemText = string.Empty;
        NotifyProgressChanged();
        ScheduleAutoSave();
    }

    [RelayCommand]
    private void RemoveChecklistItem(ChecklistItem? item)
    {
        if (item is null) return;
        ChecklistItems.Remove(item);
        ReindexChecklist();
        NotifyProgressChanged();
        ScheduleAutoSave();
    }

    [RelayCommand]
    private void ToggleChecklistItem(ChecklistItem? item)
    {
        if (item is null) return;
        item.CompletedAtUtc = item.IsCompleted ? DateTime.UtcNow : null;
        NotifyProgressChanged();
        ScheduleAutoSave();
    }

    [RelayCommand]
    private void MoveChecklistItemUp(ChecklistItem? item)
    {
        if (item is null) return;
        var idx = ChecklistItems.IndexOf(item);
        if (idx <= 0) return;
        ChecklistItems.Move(idx, idx - 1);
        ReindexChecklist();
        ScheduleAutoSave();
    }

    [RelayCommand]
    private void MoveChecklistItemDown(ChecklistItem? item)
    {
        if (item is null) return;
        var idx = ChecklistItems.IndexOf(item);
        if (idx < 0 || idx >= ChecklistItems.Count - 1) return;
        ChecklistItems.Move(idx, idx + 1);
        ReindexChecklist();
        ScheduleAutoSave();
    }

    private void ReindexChecklist()
    {
        for (var i = 0; i < ChecklistItems.Count; i++)
            ChecklistItems[i].SortOrder = i + 1;
    }

    private void NotifyProgressChanged()
    {
        OnPropertyChanged(nameof(CompletedCount));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ProgressLabel));
        OnPropertyChanged(nameof(HasChecklist));
    }

    [RelayCommand]
    private Task AddFileAttachmentAsync() => AddAttachmentAsync(false);

    [RelayCommand]
    private Task AddImageAttachmentAsync() => AddAttachmentAsync(true);

    [RelayCommand]
    private async Task AddAttachmentAsync(bool isInlineImage)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = isInlineImage ? "Selecionar imagem" : "Anexar arquivo",
            Filter = isInlineImage
                ? "Imagens (*.png;*.jpg;*.jpeg;*.gif;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.webp"
                : "Todos os arquivos (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true) return;
        var att = await _attachments.SaveFileAttachmentAsync(Model.Id, dialog.FileName, isInlineImage);
        Attachments.Add(att);
        Model.Attachments.Add(att);
        _syncBus.Publish(Model.Id, NoteChangeKind.Updated, $"vm:{GetHashCode()}");
    }

    [RelayCommand]
    private async Task RemoveAttachmentAsync(MemoAttachment? att)
    {
        if (att is null) return;
        await _attachments.DeleteAttachmentFileAsync(att.StoredRelativePath);
        Attachments.Remove(att);
        Model.Attachments.Remove(att);
        await SaveNowAsync();
    }

    [RelayCommand]
    private void OpenAttachment(MemoAttachment? att)
    {
        if (att is null) return;
        var fullPath = _attachments.ResolveAbsolutePath(att.StoredRelativePath);
        if (File.Exists(fullPath))
        {
            Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true });
        }
    }

    [RelayCommand]
    private async Task ToggleShareAsync()
    {
        Model.IsShared = !Model.IsShared;
        if (Model.IsShared && string.IsNullOrWhiteSpace(Model.ShareToken))
            Model.ShareToken = LocalShareServer.GenerateShareToken();

        IsShared = Model.IsShared;
        Model = await _repo.UpdateAsync(Model, checkConcurrency: false);
        await _shareServer.EnsureStateAsync();
        ShareUrl = Model.IsShared && Model.ShareToken is not null
            ? _shareServer.BuildShareUrl(Model.Id, Model.ShareToken)
            : string.Empty;
        _syncBus.Publish(Model.Id, NoteChangeKind.ShareStateChanged, $"vm:{GetHashCode()}");
    }

    [RelayCommand]
    private async Task SetShareModeAsync(ShareAccessMode mode)
    {
        ShareMode = mode;
        Model.ShareMode = mode;
        Model = await _repo.UpdateAsync(Model, checkConcurrency: false);
        _syncBus.Publish(Model.Id, NoteChangeKind.ShareStateChanged, $"vm:{GetHashCode()}");
    }

    [RelayCommand]
    private async Task RevokeShareTokenAsync()
    {
        Model.ShareToken = LocalShareServer.GenerateShareToken();
        Model = await _repo.UpdateAsync(Model, checkConcurrency: false);
        ShareUrl = Model.IsShared ? _shareServer.BuildShareUrl(Model.Id, Model.ShareToken!) : string.Empty;
        _syncBus.Publish(Model.Id, NoteChangeKind.ShareStateChanged, $"vm:{GetHashCode()}");
    }

    [RelayCommand]
    private void CopyShareUrl()
    {
        if (!string.IsNullOrWhiteSpace(ShareUrl))
            System.Windows.Clipboard.SetText(ShareUrl);
    }

    [RelayCommand]
    private void OpenInFullEditor() => _widgetManager.OpenFullEditor(Model.Id);

    [RelayCommand]
    private void OpenCustomization() => _widgetManager.OpenCustomizationPanel(Model);

    public void Dispose()
    {
        _syncBus.NoteChanged -= OnExternalNoteChanged;
        _themeService.ThemeChanged -= OnThemeChanged;
        _debounceCts?.Cancel();
        _lifetimeCts.Cancel();
        _lifetimeCts.Dispose();
    }
}
