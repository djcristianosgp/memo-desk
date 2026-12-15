using MemoDesk.Core.Entities;
using MemoDesk.Core.Models;

namespace MemoDesk.Core.Interfaces;

public interface IBackupService
{
    Task<string> CreateBackupAsync(string reason = "manual", CancellationToken ct = default);
    Task<string> CreateBackupToAsync(string destinationFilePath, CancellationToken ct = default);
    Task RestoreBackupAsync(string backupFilePath, CancellationToken ct = default);
    IReadOnlyList<FileInfo> ListBackups();
    Task EnforceRetentionPolicyAsync(int maxBackups, CancellationToken ct = default);
}

public interface ISettingsService
{
    Task<AppSettings> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(AppSettings settings, CancellationToken ct = default);
    AppSettings Current { get; }
}

public interface IAttachmentService
{
    Task<MemoAttachment> SaveFileAttachmentAsync(Guid memoId, string sourceFilePath, bool isInlineImage, CancellationToken ct = default);
    string ResolveAbsolutePath(string storedRelativePath);
    Task DeleteAttachmentFileAsync(string storedRelativePath, CancellationToken ct = default);
}

public interface ILocalShareServer : IAsyncDisposable
{
    bool IsRunning { get; }
    int Port { get; }
    string? LocalIpAddress { get; }
    string BuildShareUrl(Guid noteId, string token);
    IReadOnlyList<ConnectedPeerInfo> GetConnectedPeers();
    Task EnsureStateAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
}

public interface IUpdateService
{
    string CurrentVersion { get; }
    Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default);
    Task<string> DownloadAndVerifyInstallerAsync(
        UpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken ct = default);
    void LaunchExternalUpdaterAndExit(string installerPath, string targetAppExePath);
}

public interface INoteSyncBus
{
    event EventHandler<NoteChangedEventArgs>? NoteChanged;
    void Publish(Guid noteId, NoteChangeKind kind, string source = "app");
}

public enum NoteChangeKind
{
    Created,
    Updated,
    Deleted,
    Restored,
    WidgetStateChanged,
    ShareStateChanged
}

public sealed class NoteChangedEventArgs(Guid noteId, NoteChangeKind kind, string source) : EventArgs
{
    public Guid NoteId { get; } = noteId;
    public NoteChangeKind Kind { get; } = kind;
    public string Source { get; } = source;
}
