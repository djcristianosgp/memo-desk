using System.IO;
using System.Windows;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using WpfApplication = System.Windows.Application;

namespace MemoDesk.App.Views;

public partial class UpdateAvailableWindow : Window
{
    private readonly UpdateCheckResult _update;
    private readonly IUpdateService _updateService;
    private readonly Action<double>? _externalProgress;
    private bool _isDownloading;

    public UpdateAvailableWindow(
        UpdateCheckResult update,
        IUpdateService updateService,
        Action<double>? externalProgress = null)
    {
        InitializeComponent();
        _update = update;
        _updateService = updateService;
        _externalProgress = externalProgress;

        var dateText = update.PublishedAt.HasValue
            ? update.PublishedAt.Value.ToLocalTime().ToString("dd/MM/yyyy")
            : "Data não informada";
        var sizeText = update.InstallerSizeBytes.HasValue
            ? $" • {update.InstallerSizeBytes.Value / (1024.0 * 1024.0):0.0} MB"
            : string.Empty;

        VersionSummaryText.Text =
            $"Instalada: v{update.CurrentVersion}  →  Nova: v{update.LatestVersion} ({dateText}{sizeText})";
        ReleaseNotesText.Text = FormatReleaseNotes(update.ReleaseNotes);
    }

    private static string FormatReleaseNotes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Melhorias gerais de desempenho, estabilidade e correções.";

        var lines = raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => !l.StartsWith("**Full Changelog**", StringComparison.OrdinalIgnoreCase))
            .Distinct()
            .Select(l =>
            {
                if (l.StartsWith("### ")) return $"\n{l[4..]}:";
                if (l.StartsWith("- ")) return $"• {l[2..]}";
                return l.Replace("**", string.Empty);
            });

        var formatted = string.Join(Environment.NewLine, lines).Trim();
        return string.IsNullOrWhiteSpace(formatted)
            ? "Melhorias gerais de desempenho, estabilidade e correções."
            : formatted;
    }

    private void OnLaterClick(object sender, RoutedEventArgs e)
    {
        if (_isDownloading) return;
        Close();
    }

    private async void OnUpdateNowClick(object sender, RoutedEventArgs e)
    {
        if (_isDownloading) return;
        _isDownloading = true;

        UpdateNowButton.IsEnabled = false;
        LaterButton.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressStatusText.Text = "Baixando instalador...";

        try
        {
            var progress = new Progress<double>(pct =>
            {
                DownloadProgressBar.Value = pct;
                ProgressPercentText.Text = $"{pct:0}%";
                _externalProgress?.Invoke(pct);
                if (pct >= 99.9)
                    ProgressStatusText.Text = "Validando integridade SHA-256...";
            });

            var installerPath = await _updateService.DownloadAndVerifyInstallerAsync(_update, progress);
            ProgressStatusText.Text = "Iniciando instalador...";
            var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "MemoDesk.App.exe");
            _updateService.LaunchExternalUpdaterAndExit(installerPath, exePath);
            WpfApplication.Current.Shutdown();
        }
        catch (Exception ex)
        {
            _isDownloading = false;
            UpdateNowButton.IsEnabled = true;
            LaterButton.IsEnabled = true;
            ProgressStatusText.Text = $"Erro: {ex.Message}";
            System.Windows.MessageBox.Show(
                $"Não foi possível concluir a atualização:\n{ex.Message}",
                "Erro na atualização — MemoDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
