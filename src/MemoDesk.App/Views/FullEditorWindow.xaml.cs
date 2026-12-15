using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MemoDesk.App.Services;
using MemoDesk.App.ViewModels;
using MemoDesk.Core.Interfaces;
using Image = System.Windows.Controls.Image;

namespace MemoDesk.App.Views;

public partial class FullEditorWindow : Window
{
    private readonly NoteEditorViewModel _vm;
    private readonly IAttachmentService _attachmentService;
    private readonly IWidgetManagerService _widgetManager;
    private bool _loadingDocument;

    public FullEditorWindow(
        NoteEditorViewModel vm,
        IAttachmentService attachmentService,
        IWidgetManagerService widgetManager)
    {
        InitializeComponent();
        _vm = vm;
        _attachmentService = attachmentService;
        _widgetManager = widgetManager;
        DataContext = vm;
        WindowMaximizeHelper.Attach(this);

        LoadFlowDocument();
        Closed += async (_, _) =>
        {
            await _vm.SaveNowAsync();
            _vm.Dispose();
        };
    }

    private void LoadFlowDocument()
    {
        _loadingDocument = true;
        try
        {
            if (!string.IsNullOrWhiteSpace(_vm.RichContent))
            {
                try
                {
                    using var ms = new MemoryStream(Encoding.UTF8.GetBytes(_vm.RichContent));
                    if (XamlReader.Load(ms) is FlowDocument doc)
                    {
                        RichEditor.Document = doc;
                        return;
                    }
                }
                catch { }
            }

            var fallback = new FlowDocument();
            if (!string.IsNullOrEmpty(_vm.PlainTextContent))
                fallback.Blocks.Add(new Paragraph(new Run(_vm.PlainTextContent)));
            RichEditor.Document = fallback;
        }
        finally
        {
            _loadingDocument = false;
        }
    }

    private void OnRichTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loadingDocument) return;
        try
        {
            var range = new TextRange(RichEditor.Document.ContentStart, RichEditor.Document.ContentEnd);
            _vm.PlainTextContent = range.Text.TrimEnd('\r', '\n');
            _vm.RichContent = XamlWriter.Save(RichEditor.Document);
        }
        catch { }
    }

    private void OnHighlightClick(object sender, RoutedEventArgs e)
    {
        if (RichEditor.Selection.IsEmpty) return;
        RichEditor.Selection.ApplyPropertyValue(
            TextElement.BackgroundProperty,
            new SolidColorBrush(System.Windows.Media.Color.FromRgb(254, 240, 138)));
    }

    private async void OnInsertImageClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Inserir imagem na nota",
            Filter = "Imagens (*.png;*.jpg;*.jpeg;*.gif;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.webp"
        };
        if (dialog.ShowDialog() != true) return;

        var att = await _attachmentService.SaveFileAttachmentAsync(_vm.Model.Id, dialog.FileName, isInlineImage: true);
        _vm.Attachments.Add(att);

        var fullPath = _attachmentService.ResolveAbsolutePath(att.StoredRelativePath);
        var img = new Image
        {
            Source = new BitmapImage(new Uri(fullPath)),
            MaxHeight = 260,
            Stretch = Stretch.Uniform
        };
        new InlineUIContainer(img, RichEditor.CaretPosition);
    }

    private void OnToggleChecklistSectionClick(object sender, RoutedEventArgs e)
    {
        if (_vm.ChecklistItems.Count == 0)
        {
            _vm.NewChecklistItemText = "Novo item";
            _vm.AddChecklistItemCommand.Execute(null);
        }
    }

    private async void OnPinToDesktopClick(object sender, RoutedEventArgs e)
    {
        await _vm.SaveNowAsync();
        await _widgetManager.OpenOrFocusWidgetAsync(_vm.Model.Id);
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseWindowClick(object sender, RoutedEventArgs e) => Close();
}
