using System.Net;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using MemoDesk.Infrastructure.Paths;
using MemoDesk.Updater;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MemoDesk.Tests;

public sealed class UpdaterTests
{
    [Fact]
    public void SemVer_ComparesCorrectly()
    {
        Assert.True(SemVer.TryParse("v1.2.0", out var v120));
        Assert.True(SemVer.TryParse("1.10.0", out var v1100));
        Assert.True(SemVer.TryParse("1.2.0-beta.1", out var v120Beta));

        Assert.True(v1100 > v120);
        Assert.True(v120 > v120Beta);
    }

    [Fact]
    public void ChangelogParser_ExtractsVersionSections()
    {
        const string md = """
        # Changelog

        ## [0.2.0] - 2026-12-20

        ### Added
        - Novo recurso de compartilhamento.

        ### Fixed
        - Correção no posicionamento multi-monitor.
        """;

        var entry = ChangelogParser.ParseVersion(md, "v0.2.0");
        Assert.NotNull(entry);
        Assert.Equal("0.2.0", entry!.Version);
        Assert.Equal("2026-12-20", entry.Date);
        Assert.Single(entry.Added);
        Assert.Single(entry.Fixed);
    }

    [Fact]
    public async Task DownloadAndVerifyInstaller_RejectsBadSha256()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"MemoDeskUpdTests_{Guid.NewGuid():N}");
        try
        {
            var paths = new LocalAppPaths(tempRoot);
            var payload = "fake-installer-binary"u8.ToArray();
            var handler = new FakeHttpHandler(payload);
            var http = new HttpClient(handler);
            var service = new GitHubUpdateService(paths, NullLogger<GitHubUpdateService>.Instance, http);

            var badUpdate = new UpdateCheckResult(
                true, "0.1.0", "0.2.0", DateTimeOffset.UtcNow, "Notes",
                "https://github.com/djcristianosgp/memo-desk/releases/download/v0.2.0/MemoDesk-Setup-x64.exe",
                payload.Length,
                "0000000000000000000000000000000000000000000000000000000000000000");

            await Assert.ThrowsAsync<InvalidDataException>(() =>
                service.DownloadAndVerifyInstallerAsync(badUpdate));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void PasswordHasher_HashesAndVerifiesCorrectly()
    {
        var hash = MemoDesk.Core.Security.PasswordHasher.Hash("Segredo@123");
        Assert.True(MemoDesk.Core.Security.PasswordHasher.Verify("Segredo@123", hash));
        Assert.False(MemoDesk.Core.Security.PasswordHasher.Verify("Errada", hash));
    }

    private sealed class FakeHttpHandler(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var msg = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes)
            };
            return Task.FromResult(msg);
        }
    }
}
