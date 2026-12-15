using System.Windows;
using MemoDesk.Core.Entities;

namespace MemoDesk.App.Views;

public partial class DeleteCategoryWindow : Window
{
    public Guid? TargetCategoryId { get; private set; }

    public DeleteCategoryWindow(string categoryName, int itemCount, IReadOnlyList<Category> otherCategories)
    {
        InitializeComponent();
        SummaryText.Text = $"A categoria \"{categoryName}\" possui {itemCount} item(ns) vinculado(s). Escolha o destino desses itens:";

        TargetCategoryBox.ItemsSource = otherCategories;
        if (otherCategories.Count > 0)
        {
            TargetCategoryBox.SelectedIndex = 0;
        }
        else
        {
            MoveCategoryRadio.IsEnabled = false;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        TargetCategoryId = MoveCategoryRadio.IsChecked == true && TargetCategoryBox.SelectedItem is Category target
            ? target.Id
            : null;
        DialogResult = true;
        Close();
    }
}
