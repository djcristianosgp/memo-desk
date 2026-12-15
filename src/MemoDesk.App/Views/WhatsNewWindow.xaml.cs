using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MemoDesk.Core.Models;
using Brush = System.Windows.Media.Brush;

namespace MemoDesk.App.Views;

public partial class WhatsNewWindow : Window
{
    public WhatsNewWindow(ReleaseChangelogEntry entry)
    {
        InitializeComponent();
        TitleText.Text = $"MemoDesk v{entry.Version} instalado";
        SubtitleText.Text = $"Publicado em {entry.Date}";

        AddGroup("Novos recursos", entry.Added);
        AddGroup("Melhorias", entry.Changed);
        AddGroup("Correções", entry.Fixed);
    }

    private void AddGroup(string header, IReadOnlyList<string> items)
    {
        if (items.Count == 0) return;

        SectionsPanel.Children.Add(new TextBlock
        {
            Text = header,
            FontWeight = FontWeights.SemiBold,
            FontSize = 14,
            Margin = new Thickness(0, 8, 0, 6),
            Foreground = (Brush)FindResource("PrimaryBrush")
        });

        foreach (var item in items)
        {
            SectionsPanel.Children.Add(new TextBlock
            {
                Text = $"• {item}",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Margin = new Thickness(8, 0, 0, 4),
                Foreground = (Brush)FindResource("OnSurfaceBrush")
            });
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
