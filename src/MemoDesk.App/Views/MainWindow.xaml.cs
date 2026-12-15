using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MemoDesk.App.Services;
using MemoDesk.App.ViewModels;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MemoDesk.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly ISettingsService _settingsService;
    private bool _forceExit;

    public MainWindow(MainViewModel vm, ISettingsService settingsService)
    {
        InitializeComponent();
        _vm = vm;
        _settingsService = settingsService;
        DataContext = vm;
        WindowMaximizeHelper.Attach(this);

        PreviewKeyDown += OnPreviewKeyDown;
    }

    public void AllowShutdown() => _forceExit = true;

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            e.Handled = true;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_forceExit && _settingsService.Current.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private async void OnCardCategorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is System.Windows.Controls.ComboBox { IsDropDownOpen: true, DataContext: MemoItem item, SelectedValue: var val })
        {
            await _vm.ChangeItemCategoryAsync(item, val as Guid?);
        }
    }

    private async void OnChatMessageKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await _vm.Messenger.SendTextCommand.ExecuteAsync(null);
            e.Handled = true;
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
