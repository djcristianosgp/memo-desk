using System.Windows;
using System.Windows.Controls;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;

namespace MemoDesk.App.Views;

public partial class CreateTaskFromMessageWindow : Window
{
    private readonly ChatMessage _sourceMessage;
    private readonly ICollaborationService _collaborationService;

    public MemoItem? CreatedTask { get; private set; }

    public CreateTaskFromMessageWindow(ChatMessage sourceMessage, ICollaborationService collaborationService)
    {
        InitializeComponent();
        _sourceMessage = sourceMessage;
        _collaborationService = collaborationService;

        SourceInfoText.Text = $"Origem: {sourceMessage.SenderName} em {sourceMessage.SentAtUtc.ToLocalTime():dd/MM/yyyy HH:mm}";
        var raw = sourceMessage.TextContent?.Trim() ?? string.Empty;
        TitleBox.Text = raw.Length > 60 ? raw[..57] + "..." : (string.IsNullOrEmpty(raw) ? "Tarefa da conversa" : raw);
        DescriptionBox.Text = raw;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private async void OnCreateClick(object sender, RoutedEventArgs e)
    {
        var title = TitleBox.Text.Trim();
        if (string.IsNullOrEmpty(title))
        {
            System.Windows.MessageBox.Show("Informe o título da tarefa.", "MemoDesk", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var priority = PriorityBox.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
                       Enum.TryParse<TaskPriority>(tag, out var parsed)
            ? parsed
            : TaskPriority.Normal;

        DateTime? dueUtc = DueDatePicker.SelectedDate.HasValue
            ? DateTime.SpecifyKind(DueDatePicker.SelectedDate.Value.Date.AddHours(18), DateTimeKind.Local).ToUniversalTime()
            : null;

        var checklistLines = ChecklistBox.Text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        CreatedTask = await _collaborationService.CreateTaskFromMessageAsync(
            _sourceMessage,
            title,
            DescriptionBox.Text.Trim(),
            priority,
            dueUtc,
            checklistLines);

        DialogResult = true;
        Close();
    }
}
