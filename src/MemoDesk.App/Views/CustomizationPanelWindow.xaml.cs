using System.Windows;
using MemoDesk.App.ViewModels;

namespace MemoDesk.App.Views;

public partial class CustomizationPanelWindow : Window
{
    private readonly NoteEditorViewModel _vm;

    public CustomizationPanelWindow(NoteEditorViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private void OnDecreaseFontClick(object sender, RoutedEventArgs e)
    {
        if (_vm.FontSize > 10) _vm.FontSize -= 1;
    }

    private void OnIncreaseFontClick(object sender, RoutedEventArgs e)
    {
        if (_vm.FontSize < 28) _vm.FontSize += 1;
    }

    private void OnPickCustomColorClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.ColorDialog();
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        var c = dialog.Color;
        var bgHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        var rH = (byte)Math.Max(0, c.R - 18);
        var gH = (byte)Math.Max(0, c.G - 18);
        var bH = (byte)Math.Max(0, c.B - 18);
        var headerHex = $"#{rH:X2}{gH:X2}{bH:X2}";
        var luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        var textHex = luminance > 0.55 ? "#1B1B22" : "#FFFFFF";

        _vm.ApplyCustomColors(bgHex, headerHex, textHex);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
