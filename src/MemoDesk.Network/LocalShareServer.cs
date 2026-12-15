using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Exceptions;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace MemoDesk.Network;

public sealed class LocalShareServer(
    IMemoRepository memoRepository,
    ISettingsService settingsService,
    INoteSyncBus syncBus,
    ILogger<LocalShareServer> logger) : ILocalShareServer
{
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly ConcurrentDictionary<string, ConnectedPeerInfo> _peers = new();
    private WebApplication? _app;
    private int _activePort;
    private string? _localIp;

    public bool IsRunning => _app is not null;
    public int Port => _activePort;
    public string? LocalIpAddress => _localIp;

    public static string GenerateShareToken()
    {
        Span<byte> bytes = stackalloc byte[24];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    public string BuildShareUrl(Guid noteId, string token)
    {
        var ip = _localIp ?? ResolveLocalIpAddress() ?? "127.0.0.1";
        var port = _activePort > 0 ? _activePort : settingsService.Current.LocalSharePort;
        return $"http://{ip}:{port}/share/{noteId}?token={Uri.EscapeDataString(token)}";
    }

    public IReadOnlyList<ConnectedPeerInfo> GetConnectedPeers()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-15);
        return _peers.Values
            .Where(p => p.LastSeenUtc >= cutoff)
            .OrderByDescending(p => p.LastSeenUtc)
            .ToList();
    }

    public async Task EnsureStateAsync(CancellationToken ct = default)
    {
        await _lifecycleGate.WaitAsync(ct);
        try
        {
            var sharedNotes = await memoRepository.GetSharedNotesAsync(ct);
            if (sharedNotes.Count == 0)
            {
                await StopInternalAsync(ct);
                return;
            }

            if (_app is not null)
                return;

            await StartInternalAsync(ct);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        await _lifecycleGate.WaitAsync(ct);
        try
        {
            await StopInternalAsync(ct);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task StartInternalAsync(CancellationToken ct)
    {
        _localIp = ResolveLocalIpAddress() ?? "127.0.0.1";
        var preferredPort = settingsService.Current.LocalSharePort;
        _activePort = FindAvailablePort(preferredPort);

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls($"http://0.0.0.0:{_activePort}");

        var app = builder.Build();

        // Security middleware: restrict to private/loopback LAN and validate CSRF header on writes
        app.Use(async (context, next) =>
        {
            var remoteIp = context.Connection.RemoteIpAddress;
            if (remoteIp is not null && !IsLocalOrPrivateNetwork(remoteIp))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsync("Acesso permitido apenas na rede local.");
                return;
            }

            if (HttpMethods.IsPut(context.Request.Method) || HttpMethods.IsPost(context.Request.Method))
            {
                var origin = context.Request.Headers.Origin.ToString();
                if (!string.IsNullOrEmpty(origin) && Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
                {
                    if (!originUri.Host.Equals(context.Request.Host.Host, StringComparison.OrdinalIgnoreCase))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await context.Response.WriteAsync("Origem não autorizada (CSRF).");
                        return;
                    }
                }
            }

            await next();
        });

        app.MapGet("/share/{id:guid}", HandleGetShareHtmlAsync);
        app.MapGet("/api/share/{id:guid}", HandleGetShareJsonAsync);
        app.MapPut("/api/share/{id:guid}", HandleUpdateShareJsonAsync);

        try
        {
            await app.StartAsync(ct);
            _app = app;
            logger.LogInformation("Servidor de compartilhamento LAN iniciado em http://{Ip}:{Port}", _localIp, _activePort);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha ao iniciar servidor de compartilhamento LAN na porta {Port}. Verifique o Firewall do Windows.", _activePort);
            await app.DisposeAsync();
            throw;
        }
    }

    private async Task StopInternalAsync(CancellationToken ct)
    {
        if (_app is null) return;
        try
        {
            await _app.StopAsync(ct);
        }
        finally
        {
            await _app.DisposeAsync();
            _app = null;
            _peers.Clear();
            logger.LogInformation("Servidor de compartilhamento LAN encerrado.");
        }
    }

    private async Task<IResult> HandleGetShareHtmlAsync(HttpContext ctx, Guid id, string? token)
    {
        var effectiveToken = ResolveToken(ctx, token);
        var item = await memoRepository.GetByShareAccessAsync(id, effectiveToken, ctx.RequestAborted);
        if (item is null)
            return Results.Unauthorized();

        TrackPeer(ctx, id);
        var html = BuildWebViewerHtml(item, effectiveToken);
        return Results.Content(html, "text/html; charset=utf-8");
    }

    private async Task<IResult> HandleGetShareJsonAsync(HttpContext ctx, Guid id, string? token)
    {
        var effectiveToken = ResolveToken(ctx, token);
        var item = await memoRepository.GetByShareAccessAsync(id, effectiveToken, ctx.RequestAborted);
        if (item is null)
            return Results.Unauthorized();

        TrackPeer(ctx, id);
        return Results.Ok(ToDto(item));
    }

    private async Task<IResult> HandleUpdateShareJsonAsync(
        HttpContext ctx,
        Guid id,
        string? token,
        SharedNoteUpdateRequest request)
    {
        var effectiveToken = ResolveToken(ctx, token);
        var item = await memoRepository.GetByShareAccessAsync(id, effectiveToken, ctx.RequestAborted);
        if (item is null)
            return Results.Unauthorized();

        if (item.ShareMode != ShareAccessMode.ReadWrite)
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        TrackPeer(ctx, id);

        item.Title = string.IsNullOrWhiteSpace(request.Title) ? item.Title : request.Title.Trim();
        item.PlainTextContent = request.PlainTextContent ?? string.Empty;
        item.Version = request.ExpectedVersion;

        if (request.ChecklistItems is not null)
        {
            item.ChecklistItems = request.ChecklistItems.Select(c => new ChecklistItem
            {
                Id = c.Id == Guid.Empty ? Guid.NewGuid() : c.Id,
                MemoItemId = item.Id,
                Text = c.Text,
                IsCompleted = c.IsCompleted,
                SortOrder = c.SortOrder,
                CompletedAtUtc = c.IsCompleted ? DateTime.UtcNow : null
            }).ToList();
        }

        try
        {
            var updated = await memoRepository.UpdateAsync(item, checkConcurrency: true, ctx.RequestAborted);
            syncBus.Publish(updated.Id, NoteChangeKind.Updated, "lan-peer");
            return Results.Ok(ToDto(updated));
        }
        catch (ConcurrencyConflictException ex)
        {
            return Results.Conflict(new
            {
                message = ex.Message,
                serverNote = ex.CurrentDatabaseItem is not null ? ToDto(ex.CurrentDatabaseItem) : null,
                clientAttempt = new { request.Title, request.PlainTextContent, request.ExpectedVersion }
            });
        }
    }

    private static string ResolveToken(HttpContext ctx, string? queryToken)
    {
        if (!string.IsNullOrWhiteSpace(queryToken))
            return queryToken;
        return ctx.Request.Headers["X-MemoDesk-Token"].ToString();
    }

    private void TrackPeer(HttpContext ctx, Guid noteId)
    {
        var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
        var ua = ctx.Request.Headers.UserAgent.ToString();
        if (ua.Length > 80) ua = ua[..80];
        var key = $"{ip}:{noteId}";
        _peers[key] = new ConnectedPeerInfo(ip, ua, DateTime.UtcNow, noteId);
    }

    private static SharedNoteDto ToDto(MemoItem item) =>
        new(
            item.Id,
            item.Title,
            item.PlainTextContent,
            item.Type,
            item.ShareMode,
            item.Version,
            item.UpdatedAtUtc,
            item.ChecklistItems
                .OrderBy(c => c.SortOrder)
                .Select(c => new SharedChecklistItemDto(c.Id, c.Text, c.IsCompleted, c.SortOrder))
                .ToList());

    private static string? ResolveLocalIpAddress()
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            foreach (var ip in ni.GetIPProperties().UnicastAddresses)
            {
                if (ip.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(ip.Address))
                {
                    return ip.Address.ToString();
                }
            }
        }
        return "127.0.0.1";
    }

    private static int FindAvailablePort(int preferredPort)
    {
        for (var port = preferredPort; port < preferredPort + 25; port++)
        {
            try
            {
                using var listener = new TcpListener(IPAddress.Any, port);
                listener.Start();
                listener.Stop();
                return port;
            }
            catch
            {
                // try next
            }
        }
        return preferredPort;
    }

    private static bool IsLocalOrPrivateNetwork(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var bytes = ip.GetAddressBytes();
        if (bytes.Length != 4) return false;
        return bytes[0] == 10 ||
               (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168) ||
               (bytes[0] == 169 && bytes[1] == 254);
    }

    private static string BuildWebViewerHtml(MemoItem item, string token)
    {
        var isWritable = item.ShareMode == ShareAccessMode.ReadWrite;
        var encodedTitle = WebUtility.HtmlEncode(item.Title);
        var encodedContent = WebUtility.HtmlEncode(item.PlainTextContent);
        var encodedToken = JsonSerializer.Serialize(token);
        var modeLabel = isWritable ? "Leitura e escrita" : "Somente leitura";
        var readonlyAttr = isWritable ? "" : "readonly";
        var saveBtn = isWritable
            ? "<button id='saveBtn' onclick='saveNote()'>Salvar alterações</button>"
            : "<span class='badge'>Modo somente leitura</span>";

        return $$"""
        <!DOCTYPE html>
        <html lang="pt-BR">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1.0" />
          <title>{{encodedTitle}} — MemoDesk Rede Local</title>
          <style>
            body { font-family: 'Segoe UI', system-ui, sans-serif; background: #F4F5F7; color: #1B1B22; margin: 0; padding: 24px; }
            .card { max-width: 720px; margin: 0 auto; background: #FFFFFF; border-radius: 12px; border: 1px solid #D0D3DC; overflow: hidden; box-shadow: 0 4px 16px rgba(0,0,0,.06); }
            .header { background: {{item.HeaderHex}}; color: {{item.TextHex}}; padding: 16px 20px; display: flex; justify-content: space-between; align-items: center; }
            .body { padding: 20px; display: flex; flex-direction: column; gap: 12px; }
            input.title { font-size: 20px; font-weight: 600; border: 1px solid #D0D3DC; border-radius: 8px; padding: 8px 12px; width: 100%; box-sizing: border-box; }
            textarea.content { min-height: 260px; font-size: 14px; font-family: inherit; border: 1px solid #D0D3DC; border-radius: 8px; padding: 12px; width: 100%; box-sizing: border-box; resize: vertical; }
            .footer { display: flex; justify-content: space-between; align-items: center; padding: 12px 20px; background: #F2F3F7; border-top: 1px solid #D0D3DC; font-size: 12px; }
            button { background: #1F108E; color: #FFFFFF; border: none; border-radius: 8px; padding: 8px 16px; font-weight: 600; cursor: pointer; }
            .badge { background: #EAECEF; color: #464553; padding: 4px 10px; border-radius: 999px; font-weight: 500; }
            #status { color: #15803D; font-weight: 500; }
          </style>
        </head>
        <body>
          <div class="card">
            <div class="header">
              <strong>MemoDesk • Rede Local ({{modeLabel}})</strong>
              <span>Versão <span id="ver">{{item.Version}}</span></span>
            </div>
            <div class="body">
              <input id="title" class="title" value="{{encodedTitle}}" {{readonlyAttr}} />
              <textarea id="content" class="content" {{readonlyAttr}}>{{encodedContent}}</textarea>
            </div>
            <div class="footer">
              <span id="status">Conectado</span>
              {{saveBtn}}
            </div>
          </div>
          <script>
            let currentVersion = {{item.Version}};
            const token = {{encodedToken}};
            async function saveNote() {
              const status = document.getElementById('status');
              status.textContent = 'Salvando...';
              const res = await fetch('/api/share/{{item.Id}}?token=' + encodeURIComponent(token), {
                method: 'PUT',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                  title: document.getElementById('title').value,
                  plainTextContent: document.getElementById('content').value,
                  expectedVersion: currentVersion
                })
              });
              if (res.ok) {
                const data = await res.json();
                currentVersion = data.version;
                document.getElementById('ver').textContent = currentVersion;
                status.textContent = 'Salvo às ' + new Date().toLocaleTimeString('pt-BR');
              } else if (res.status === 409) {
                const conflict = await res.json();
                status.style.color = '#BA1A1A';
                status.textContent = 'Conflito detectado! Outro dispositivo alterou esta nota (v' + conflict.serverNote.version + '). Recarregue para mesclar.';
              } else {
                status.style.color = '#BA1A1A';
                status.textContent = 'Erro ao salvar (' + res.status + ').';
              }
            }
          </script>
        </body>
        </html>
        """;
    }

    public ValueTask DisposeAsync() => new(StopAsync());
}
