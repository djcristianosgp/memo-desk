using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Models;

public sealed record SharedNoteDto(
    Guid Id,
    string Title,
    string PlainTextContent,
    MemoItemType Type,
    ShareAccessMode ShareMode,
    int Version,
    DateTime UpdatedAtUtc,
    IReadOnlyList<SharedChecklistItemDto> ChecklistItems);

public sealed record SharedChecklistItemDto(
    Guid Id,
    string Text,
    bool IsCompleted,
    int SortOrder);

public sealed record SharedNoteUpdateRequest(
    string Title,
    string PlainTextContent,
    int ExpectedVersion,
    IReadOnlyList<SharedChecklistItemDto>? ChecklistItems = null);

public sealed record ConnectedPeerInfo(
    string ClientIp,
    string UserAgent,
    DateTime LastSeenUtc,
    Guid NoteId);

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string CurrentVersion,
    string? LatestVersion,
    DateTimeOffset? PublishedAt,
    string? ReleaseNotes,
    string? InstallerDownloadUrl,
    long? InstallerSizeBytes,
    string? ExpectedSha256);

public sealed record ReleaseChangelogEntry(
    string Version,
    string Date,
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Changed,
    IReadOnlyList<string> Fixed);
