using System.Diagnostics;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using Microsoft.Extensions.Logging;

namespace MemoDesk.Updater;

public sealed class GitHubUpdateService(
    IAppPaths paths,
    ILogger<GitHubUpdateService> logger,
    HttpClient? httpClient = null) : IUpdateService
{
    private const string RepoOwner = "djcristianosgp";
    private const string RepoName = "memo-desk";
    private const string LatestReleaseUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    private readonly HttpClient _http = httpClient ?? CreateDefaultClient();

    public string CurrentVersion
    {
        get
        {
            var entry = Assembly.GetEntryAssembly();
            var infoVer = entry?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer) && SemVer.TryParse(infoVer, out var parsed))
                return parsed.ToString();

            var ver = entry?.GetName().Version;
            return ver is null ? "0.1.0" : $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
        }
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        var current = CurrentVersion;
        try
        {
            using var response = await _http.GetAsync(LatestReleaseUrl, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Consulta ao GitHub Releases retornou {StatusCode}", response.StatusCode);
                return new UpdateCheckResult(false, current, null, null, null, null, null, null);
            }

            var release = await response.Content.ReadFromJsonAsync<GitHubReleaseDto>(cancellationToken: ct);
            if (release is null || string.IsNullOrWhiteSpace(release.TagName))
                return new UpdateCheckResult(false, current, null, null, null, null, null, null);

            if (!SemVer.TryParse(current, out var currentSemVer) ||
                !SemVer.TryParse(release.TagName, out var latestSemVer))
            {
                return new UpdateCheckResult(false, current, release.TagName, release.PublishedAt, release.Body, null, null, null);
            }

            var isNewer = latestSemVer > currentSemVer;
            var installerAsset = release.Assets?.FirstOrDefault(a =>
                a.Name is not null &&
                a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                a.Name.Contains("MemoDesk-Setup", StringComparison.OrdinalIgnoreCase));

            var checksumAsset = release.Assets?.FirstOrDefault(a =>
                a.Name is not null &&
                a.Name.Contains("checksums", StringComparison.OrdinalIgnoreCase));

            string? expectedSha = null;
            if (isNewer && checksumAsset?.BrowserDownloadUrl is not null && installerAsset?.Name is not null)
            {
                expectedSha = await FetchExpectedSha256Async(checksumAsset.BrowserDownloadUrl, installerAsset.Name, ct);
            }

            var notes = release.Body;
            if (isNewer && IsOnlyFullChangelogLink(notes))
            {
                notes = await TryFetchChangelogNotesAsync(latestSemVer.ToString(), ct) ?? notes;
            }

            var isReadyUpdate = isNewer &&
                                !string.IsNullOrWhiteSpace(installerAsset?.BrowserDownloadUrl) &&
                                !string.IsNullOrWhiteSpace(expectedSha);

            return new UpdateCheckResult(
                isReadyUpdate,
                currentSemVer.ToString(),
                latestSemVer.ToString(),
                release.PublishedAt,
                notes,
                installerAsset?.BrowserDownloadUrl,
                installerAsset?.Size,
                expectedSha);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao verificar atualizações no GitHub Releases.");
            return new UpdateCheckResult(false, current, null, null, null, null, null, null);
        }
    }

    public async Task<string> DownloadAndVerifyInstallerAsync(
        UpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.InstallerDownloadUrl))
            throw new InvalidOperationException("O instalador desta versão ainda não foi anexado à release no GitHub. Tente novamente em alguns instantes.");

        if (!update.InstallerDownloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("URL do instalador inválida ou insegura (somente HTTPS é permitido).");

        if (string.IsNullOrWhiteSpace(update.ExpectedSha256))
            throw new InvalidOperationException("Hash SHA-256 de verificação não disponível para esta release.");

        paths.EnsureCreated();
        var fileName = $"MemoDesk-Setup-{update.LatestVersion ?? "update"}.exe";
        var targetPath = Path.Combine(paths.CacheDirectory, fileName);
        var tempPath = targetPath + ".download";

        using (var response = await _http.GetAsync(update.InstallerDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            var totalBytes = response.Content.Headers.ContentLength ?? update.InstallerSizeBytes ?? -1L;

            await using var contentStream = await response.Content.ReadAsStreamAsync(ct);
            await using var fileStream = File.Create(tempPath);

            var buffer = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await contentStream.ReadAsync(buffer, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                totalRead += read;
                if (totalBytes > 0)
                    progress?.Report(Math.Min(100.0, (double)totalRead / totalBytes * 100.0));
            }
        }

        var actualSha = await ComputeSha256Async(tempPath, ct);
        if (!actualSha.Equals(update.ExpectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(tempPath);
            throw new InvalidDataException(
                $"Falha na verificação de integridade SHA-256. Esperado: {update.ExpectedSha256}, Obtido: {actualSha}");
        }

        File.Move(tempPath, targetPath, overwrite: true);
        progress?.Report(100.0);
        return targetPath;
    }

    public void LaunchExternalUpdaterAndExit(string installerPath, string targetAppExePath)
    {
        if (!File.Exists(installerPath))
            throw new FileNotFoundException("Instalador não encontrado.", installerPath);

        paths.EnsureCreated();
        var scriptPath = Path.Combine(paths.CacheDirectory, "apply-update.ps1");
        var currentPid = Environment.ProcessId;

        var scriptContent = $$"""
        $ErrorActionPreference = 'Stop'
        $pidToWait = {{currentPid}}
        try {
            $proc = Get-Process -Id $pidToWait -ErrorAction SilentlyContinue
            if ($proc) { $proc.WaitForExit(15000) | Out-Null }
        } catch {}

        $p = Start-Process -FilePath "{{installerPath}}" -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART" -Wait -PassThru
        if ($p.ExitCode -eq 0 -and (Test-Path "{{targetAppExePath}}")) {
            Start-Process -FilePath "{{targetAppExePath}}" -ArgumentList "--updated"
        }
        """;

        File.WriteAllText(scriptPath, scriptContent);
        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    public static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static bool IsOnlyFullChangelogLink(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return true;
        var lines = body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => !l.StartsWith("**Full Changelog**", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return lines.Count == 0;
    }

    private async Task<string?> TryFetchChangelogNotesAsync(string version, CancellationToken ct)
    {
        try
        {
            var url = $"https://raw.githubusercontent.com/{RepoOwner}/{RepoName}/main/CHANGELOG.md";
            var md = await _http.GetStringAsync(url, ct);
            var entry = ChangelogParser.ParseVersion(md, version);
            if (entry is null) return null;

            var sb = new System.Text.StringBuilder();
            if (entry.Added.Count > 0)
            {
                sb.AppendLine("Novos recursos:");
                foreach (var a in entry.Added) sb.AppendLine($"• {a}");
            }
            if (entry.Changed.Count > 0)
            {
                sb.AppendLine("Melhorias:");
                foreach (var c in entry.Changed) sb.AppendLine($"• {c}");
            }
            if (entry.Fixed.Count > 0)
            {
                sb.AppendLine("Correções:");
                foreach (var f in entry.Fixed) sb.AppendLine($"• {f}");
            }
            return sb.ToString().Trim();
        }
        catch
        {
            return null;
        }
    }

    private async Task<string?> FetchExpectedSha256Async(string checksumUrl, string assetName, CancellationToken ct)
    {
        if (!checksumUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        var text = await _http.GetStringAsync(checksumUrl, ct);
        foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[^1].EndsWith(assetName, StringComparison.OrdinalIgnoreCase))
            {
                return parts[0].Trim();
            }
        }
        return null;
    }

    private static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MemoDesk-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private sealed record GitHubReleaseDto(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt,
        [property: JsonPropertyName("body")] string? Body,
        [property: JsonPropertyName("assets")] List<GitHubAssetDto>? Assets);

    private sealed record GitHubAssetDto(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("size")] long? Size,
        [property: JsonPropertyName("browser_download_url")] string? BrowserDownloadUrl);
}
