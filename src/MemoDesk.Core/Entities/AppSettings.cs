using MemoDesk.Core.Enums;

namespace MemoDesk.Core.Entities;

public sealed class AppSettings
{
    public bool HasCompletedInitialSetup { get; set; }
    public string UserName { get; set; } = Environment.UserName;
    public string? UserAvatarBase64 { get; set; }
    public string? NotesPasswordHash { get; set; }

    public ThemePreference Theme { get; set; } = ThemePreference.Light;
    public bool StartWithWindows { get; set; } = true;
    public StartupWindowMode StartupWindowMode { get; set; } = StartupWindowMode.Normal;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool EnableDeadlineNotifications { get; set; } = true;

    // Global Hotkeys
    public string HotkeyNewNote { get; set; } = "Ctrl+Alt+N";
    public string HotkeyNewChecklist { get; set; } = "Ctrl+Alt+C";
    public string HotkeyToggleWidgets { get; set; } = "Ctrl+Shift+M";

    // Backup Policy
    public bool AutoBackupEnabled { get; set; } = true;
    public int MaxBackupRetentionCount { get; set; } = 5;
    public DateTime? LastBackupAtUtc { get; set; }

    // Local Network Sharing & P2P Messenger Identity
    public int LocalSharePort { get; set; } = 5085;
    public int MessengerPort { get; set; } = 5087;
    public int DiscoveryPort { get; set; } = 5086;
    public Guid PeerId { get; set; }
    public string? IdentityPublicKeyBase64 { get; set; }
    public string? IdentityPrivateKeyBase64 { get; set; }
    public string? IdentitySigningPublicKeyBase64 { get; set; }
    public string? IdentitySigningPrivateKeyBase64 { get; set; }

    // Messenger Notifications & Transfer Limits
    public bool QuietHoursEnabled { get; set; }
    public string QuietHoursStart { get; set; } = "22:00";
    public string QuietHoursEnd { get; set; } = "07:00";
    public bool HideMessagePreviewInNotifications { get; set; }
    public long MaxFileTransferBytes { get; set; } = 100 * 1024 * 1024;
    public int MaxOutboxAttempts { get; set; } = 8;

    // Updates
    public bool AutoCheckUpdates { get; set; } = true;
    public int UpdateCheckIntervalHours { get; set; } = 24;
    public string? IgnoredUpdateVersion { get; set; }
    public string? LastShownWhatsNewVersion { get; set; }
    public DateTime? LastUpdateCheckUtc { get; set; }
}
