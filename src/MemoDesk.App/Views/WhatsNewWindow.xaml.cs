using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MemoDesk.App.Services;
using MemoDesk.Core.Models;
using Brush = System.Windows.Media.Brush;

namespace MemoDesk.App.Views;

public partial class WhatsNewWindow : Window
{
    private readonly List<VersionSidebarItem> _entries;
    private string _selectedVersion = "0.1.0";

    public WhatsNewWindow(ReleaseChangelogEntry entry)
        : this([entry], entry.Version)
    {
    }

    public WhatsNewWindow(IReadOnlyList<ReleaseChangelogEntry> entries, string? activeVersion = null)
    {
        InitializeComponent();
        WindowMaximizeHelper.Attach(this);

        _entries = entries.Select(e => new VersionSidebarItem(e, FormatMonthYear(e.Date), $"v{e.Version}")).ToList();
        VersionsListBox.ItemsSource = _entries;

        var target = _entries.FirstOrDefault(x =>
            activeVersion is not null &&
            x.Entry.Version.Equals(activeVersion.TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase))
            ?? _entries.FirstOrDefault();

        if (target is not null)
        {
            VersionsListBox.SelectedItem = target;
            RenderEntry(target.Entry);
        }
    }

    private void OnVersionSelected(object sender, SelectionChangedEventArgs e)
    {
        if (VersionsListBox.SelectedItem is VersionSidebarItem item)
            RenderEntry(item.Entry);
    }

    private void RenderEntry(ReleaseChangelogEntry entry)
    {
        _selectedVersion = entry.Version;
        HeroVersionText.Text = $"v{entry.Version}";
        TitleText.Text = $"Release v{entry.Version}";
        SubtitleText.Text = FormatFullDate(entry.Date);

        SectionsPanel.Children.Clear();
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
            Margin = new Thickness(0, 12, 0, 6),
            Foreground = (Brush)FindResource("OnSurfaceBrush")
        });

        foreach (var item in items)
        {
            SectionsPanel.Children.Add(new TextBlock
            {
                Text = $"•  {item}",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                LineHeight = 20,
                Margin = new Thickness(6, 0, 0, 6),
                Foreground = (Brush)FindResource("OnSurfaceVariantBrush")
            });
        }
    }

    private static string FormatMonthYear(string rawDate)
    {
        if (DateTime.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.ToString("MMMM yyyy", new CultureInfo("pt-BR"));
        return rawDate;
    }

    private static string FormatFullDate(string rawDate)
    {
        if (DateTime.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.ToString("d 'de' MMMM 'de' yyyy", new CultureInfo("pt-BR"));
        return rawDate;
    }

    private void OnOpenGitHubReleaseClick(object sender, RoutedEventArgs e)
    {
        var url = $"https://github.com/djcristianosgp/memo-desk/releases/tag/v{_selectedVersion}";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private sealed record VersionSidebarItem(ReleaseChangelogEntry Entry, string DateLabel, string VersionLabel);
}
