using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MemoDesk.Infrastructure.Services;

public sealed class AttachmentService(
    IAppPaths paths,
    IDbContextFactory<MemoDeskDbContext> dbFactory) : IAttachmentService
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"
    };

    public async Task<MemoAttachment> SaveFileAttachmentAsync(
        Guid memoId,
        string sourceFilePath,
        bool isInlineImage,
        CancellationToken ct = default)
    {
        if (!File.Exists(sourceFilePath))
            throw new FileNotFoundException("Arquivo de origem não encontrado.", sourceFilePath);

        paths.EnsureCreated();
        var ext = Path.GetExtension(sourceFilePath);
        var isImg = isInlineImage || ImageExtensions.Contains(ext);
        var subDir = isImg ? "Images" : "Files";
        var targetName = $"{Guid.NewGuid():N}{ext}";
        var relPath = Path.Combine("Attachments", subDir, targetName);
        var fullDest = Path.Combine(paths.RootDirectory, relPath);

        await using (var src = File.OpenRead(sourceFilePath))
        await using (var dst = File.Create(fullDest))
        {
            await src.CopyToAsync(dst, ct);
        }

        var fileInfo = new FileInfo(fullDest);
        var attachment = new MemoAttachment
        {
            Id = Guid.NewGuid(),
            MemoItemId = memoId,
            FileName = Path.GetFileName(sourceFilePath),
            StoredRelativePath = relPath,
            ContentType = GuessContentType(ext),
            SizeBytes = fileInfo.Length,
            IsInlineImage = isImg,
            CreatedAtUtc = DateTime.UtcNow
        };

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.MemoAttachments.Add(attachment);
        await db.SaveChangesAsync(ct);

        return attachment;
    }

    public string ResolveAbsolutePath(string storedRelativePath) =>
        Path.Combine(paths.RootDirectory, storedRelativePath);

    public Task DeleteAttachmentFileAsync(string storedRelativePath, CancellationToken ct = default)
    {
        var fullPath = ResolveAbsolutePath(storedRelativePath);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
        return Task.CompletedTask;
    }

    private static string GuessContentType(string ext) => ext.ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        ".txt" => "text/plain",
        ".json" => "application/json",
        _ => "application/octet-stream"
    };
}
