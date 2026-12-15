using MemoDesk.Core.Entities;

namespace MemoDesk.App.Services;

public interface IWidgetManagerService
{
    Task RestoreOpenWidgetsAsync();
    Task OpenOrFocusWidgetAsync(Guid noteId);
    Task CloseWidgetAsync(Guid noteId, bool persistClosedState = true);
    void ToggleAllWidgetsVisibility();
    void CloseAllWindowsForShutdown();
    void OpenFullEditor(Guid noteId);
    void OpenCustomizationPanel(MemoItem item);
}
