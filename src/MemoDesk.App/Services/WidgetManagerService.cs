using MemoDesk.App.ViewModels;
using MemoDesk.App.Views;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace MemoDesk.App.Services;

public sealed class WidgetManagerService(
    IMemoRepository memoRepo,
    ICategoryRepository categoryRepo,
    IAttachmentService attachmentService,
    ILocalShareServer shareServer,
    INoteSyncBus syncBus,
    ThemeService themeService) : IWidgetManagerService
{
    private readonly Dictionary<Guid, FloatingWidgetWindow> _openWidgets = [];
    private readonly Dictionary<Guid, FullEditorWindow> _openEditors = [];
    private bool _widgetsHidden;

    public async Task RestoreOpenWidgetsAsync()
    {
        var openNotes = await memoRepo.GetOpenWidgetsAsync();
        foreach (var note in openNotes)
        {
            ShowWidgetWindow(note);
        }
    }

    public async Task OpenOrFocusWidgetAsync(Guid noteId)
    {
        if (_openWidgets.TryGetValue(noteId, out var existing))
        {
            if (!existing.IsVisible) existing.Show();
            if (existing.WindowState == System.Windows.WindowState.Minimized)
                existing.WindowState = System.Windows.WindowState.Normal;
            existing.Activate();
            return;
        }

        var note = await memoRepo.GetByIdAsync(noteId);
        if (note is null) return;

        if (!note.IsWidgetOpen)
        {
            note.IsWidgetOpen = true;
            note = await memoRepo.UpdateAsync(note, checkConcurrency: false);
            syncBus.Publish(note.Id, NoteChangeKind.WidgetStateChanged);
        }

        ShowWidgetWindow(note);
    }

    public async Task CloseWidgetAsync(Guid noteId, bool persistClosedState = true)
    {
        if (_openWidgets.TryGetValue(noteId, out var win))
        {
            _openWidgets.Remove(noteId);
            win.Close();
        }

        if (persistClosedState)
        {
            var note = await memoRepo.GetByIdAsync(noteId);
            if (note is not null && note.IsWidgetOpen)
            {
                note.IsWidgetOpen = false;
                await memoRepo.UpdateAsync(note, checkConcurrency: false);
                syncBus.Publish(note.Id, NoteChangeKind.WidgetStateChanged);
            }
        }
    }

    public void ToggleAllWidgetsVisibility()
    {
        _widgetsHidden = !_widgetsHidden;
        foreach (var win in _openWidgets.Values)
        {
            if (_widgetsHidden) win.Hide();
            else win.Show();
        }
    }

    public void CloseAllWindowsForShutdown()
    {
        foreach (var win in _openWidgets.Values.ToList())
            win.Close();
        _openWidgets.Clear();

        foreach (var ed in _openEditors.Values.ToList())
            ed.Close();
        _openEditors.Clear();
    }

    public async void OpenFullEditor(Guid noteId)
    {
        if (_openEditors.TryGetValue(noteId, out var existing))
        {
            existing.Activate();
            return;
        }

        var note = await memoRepo.GetByIdAsync(noteId);
        if (note is null) return;

        var vm = CreateEditorVm(note);
        var editor = new FullEditorWindow(vm, attachmentService, this);
        _openEditors[noteId] = editor;
        editor.Closed += (_, _) => _openEditors.Remove(noteId);
        editor.Show();
    }

    public void OpenCustomizationPanel(MemoItem item)
    {
        var vm = CreateEditorVm(item);
        var panel = new CustomizationPanelWindow(vm);
        panel.Closed += (_, _) => vm.Dispose();
        panel.Show();
    }

    private void ShowWidgetWindow(MemoItem note)
    {
        if (_openWidgets.ContainsKey(note.Id)) return;
        var vm = CreateEditorVm(note);
        var widget = new FloatingWidgetWindow(vm, this);
        _openWidgets[note.Id] = widget;
        widget.Closed += (_, _) => _openWidgets.Remove(note.Id);
        widget.Show();
    }

    private NoteEditorViewModel CreateEditorVm(MemoItem note) =>
        new(note, memoRepo, categoryRepo, attachmentService, shareServer, syncBus, this, themeService);
}
