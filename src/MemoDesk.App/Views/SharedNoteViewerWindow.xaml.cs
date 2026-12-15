using System.Windows;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;

namespace MemoDesk.App.Views;

public partial class SharedNoteViewerWindow : Window
{
    private readonly ChatMessage _message;
    private readonly IP2pMessengerService _messenger;

    public SharedNoteViewerWindow(ChatMessage message, IP2pMessengerService messenger)
    {
        InitializeComponent();
        _message = message;
        _messenger = messenger;

        var canEdit = !message.IsShareRevoked &&
                      !message.IsOutgoing &&
                      message.SharedNoteMode == ShareAccessMode.ReadWrite;

        SenderText.Text = $"Compartilhada por {message.SenderName}";
        ModeBadgeText.Text = message.IsShareRevoked
            ? "Acesso revogado"
            : message.SharedNoteMode == ShareAccessMode.ReadWrite
                ? "Leitura e escrita"
                : "Somente leitura";

        TitleBox.Text = message.SharedNoteTitle ?? string.Empty;
        ContentBox.Text = message.SharedNoteContent ?? string.Empty;

        TitleBox.IsReadOnly = !canEdit;
        ContentBox.IsReadOnly = !canEdit;
        SaveButton.Visibility = canEdit ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnSaveRemoteClick(object sender, RoutedEventArgs e)
    {
        SaveButton.IsEnabled = false;
        StatusText.Text = "Enviando alterações...";

        var ok = await _messenger.SendSharedNoteEditAsync(_message, TitleBox.Text, ContentBox.Text);
        if (ok)
        {
            _message.SharedNoteTitle = TitleBox.Text;
            _message.SharedNoteContent = ContentBox.Text;
            StatusText.Text = $"Salvo às {DateTime.Now:HH:mm:ss}";
        }
        else
        {
            StatusText.Text = "Acesso revogado ou remetente offline.";
            TitleBox.IsReadOnly = true;
            ContentBox.IsReadOnly = true;
            SaveButton.Visibility = Visibility.Collapsed;
        }
        SaveButton.IsEnabled = true;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
