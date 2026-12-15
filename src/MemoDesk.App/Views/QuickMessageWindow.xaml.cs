using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;

namespace MemoDesk.App.Views;

public partial class QuickMessageWindow : Window
{
    private readonly IP2pMessengerService _messenger;
    private readonly IChatRepository _chatRepo;
    private readonly Action _openCentralAction;

    public QuickMessageWindow(IP2pMessengerService messenger, IChatRepository chatRepo, Action openCentralAction)
    {
        InitializeComponent();
        _messenger = messenger;
        _chatRepo = chatRepo;
        _openCentralAction = openCentralAction;

        Loaded += async (_, _) => await LoadConversationsAsync();
    }

    private async Task LoadConversationsAsync()
    {
        var convs = await _chatRepo.GetConversationsAsync();
        ConversationBox.ItemsSource = convs;
        if (convs.Count > 0)
            ConversationBox.SelectedIndex = 0;
    }

    private async void OnConversationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ConversationBox.SelectedItem is not ChatConversation conv) return;
        var msgs = await _chatRepo.GetMessagesPagedAsync(conv.Id, 30);
        MessagesList.ItemsSource = msgs;
        MessagesScroll.ScrollToEnd();
    }

    private async void OnSendClick(object sender, RoutedEventArgs e) => await SendAsync();

    private async void OnInputKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            await SendAsync();
        }
    }

    private async Task SendAsync()
    {
        if (ConversationBox.SelectedItem is not ChatConversation conv) return;
        var text = MessageBoxInput.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;

        MessageBoxInput.Text = string.Empty;
        await _messenger.SendTextMessageAsync(conv.Id, text);
        var msgs = await _chatRepo.GetMessagesPagedAsync(conv.Id, 30);
        MessagesList.ItemsSource = msgs;
        MessagesScroll.ScrollToEnd();
    }

    private void OnOpenCentralClick(object sender, RoutedEventArgs e)
    {
        _openCentralAction();
        Close();
    }
}
