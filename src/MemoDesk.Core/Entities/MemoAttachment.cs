namespace MemoDesk.Core.Entities;

public sealed class MemoAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MemoItemId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string StoredRelativePath { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public bool IsInlineImage { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public MemoItem? MemoItem { get; set; }
}
