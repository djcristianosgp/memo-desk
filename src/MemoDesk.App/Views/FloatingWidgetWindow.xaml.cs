using System.Windows;
using System.Windows.Input;
using MemoDesk.App.Services;
using MemoDesk.App.ViewModels;
using MemoDesk.Core.Enums;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MemoDesk.App.Views;

public partial class FloatingWidgetWindow : Window
{
    private readonly NoteEditorViewModel _vm;
    private readonly IWidgetManagerService _widgetManager;
    private bool _isInitializingGeometry = true;
    private double _expandedHeight;

    public Guid NoteId => _vm.Model.Id;

    public FloatingWidgetWindow(NoteEditorViewModel vm, IWidgetManagerService widgetManager)
    {
        InitializeComponent();
        _vm = vm;
        _widgetManager = widgetManager;
        DataContext = vm;

        var (left, top, width, height) = ScreenBoundsHelper.EnsureVisibleOnScreen(
            vm.Model.WidgetLeft,
            vm.Model.WidgetTop,
            vm.Model.WidgetWidth,
            vm.Model.WidgetHeight);

        Left = left;
        Top = top;
        Width = width;
        Height = vm.IsCollapsed ? 62 : height;
        _expandedHeight = height;

        Loaded += (_, _) => _isInitializingGeometry = false;
        LocationChanged += OnGeometryChanged;
        SizeChanged += OnGeometryChanged;
        Deactivated += OnWindowDeactivated;
        Closed += (_, _) => _vm.Dispose();
    }

    private void OnGeometryChanged(object? sender, EventArgs e)
    {
        if (_isInitializingGeometry || WindowState != WindowState.Normal) return;
        _vm.Model.WidgetLeft = Left;
        _vm.Model.WidgetTop = Top;
        _vm.WidgetWidth = Width;
        if (!_vm.IsCollapsed)
        {
            _expandedHeight = Height;
            _vm.WidgetHeight = Height;
        }
        _vm.ScheduleAutoSave();
    }

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            if (e.ClickCount == 2)
            {
                OnToggleCollapseClick(sender, e);
            }
            else if (e.LeftButton == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException)
                {
                    // Ignora caso o botão do mouse seja solto antes do início do arrasto
                }
            }
        }
    }

    private void OnToggleCollapseClick(object sender, RoutedEventArgs e)
    {
        _vm.IsCollapsed = !_vm.IsCollapsed;
        if (_vm.IsCollapsed)
        {
            _expandedHeight = Height;
            Height = 62;
        }
        else
        {
            Height = Math.Max(220, _expandedHeight);
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_vm.CollapseOnFocusLoss && !_vm.IsCollapsed)
        {
            _vm.IsCollapsed = true;
            _expandedHeight = Height;
            Height = 62;
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnOpenContextMenuClick(object sender, RoutedEventArgs e)
    {
        if (MenuButton.ContextMenu is not null)
        {
            MenuButton.ContextMenu.PlacementTarget = MenuButton;
            MenuButton.ContextMenu.DataContext = _vm;
            MenuButton.ContextMenu.IsOpen = true;
        }
    }

    private void OnSwitchTypeClick(object sender, RoutedEventArgs e)
    {
        _vm.ItemType = _vm.ItemType == MemoItemType.Checklist ? MemoItemType.Note : MemoItemType.Checklist;
        _vm.ScheduleAutoSave();
    }

    private void OnNewChecklistItemKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _vm.AddChecklistItemCommand.Execute(null);
            e.Handled = true;
        }
    }

    private async void OnCloseClick(object sender, RoutedEventArgs e)
    {
        await _vm.SaveNowAsync();
        await _widgetManager.CloseWidgetAsync(NoteId, persistClosedState: true);
    }
}
