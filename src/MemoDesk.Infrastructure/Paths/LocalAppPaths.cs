using MemoDesk.Core.Interfaces;

namespace MemoDesk.Infrastructure.Paths;

public sealed class LocalAppPaths : IAppPaths
{
    public LocalAppPaths(string? customRoot = null)
    {
        RootDirectory = string.IsNullOrWhiteSpace(customRoot)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MemoDesk")
            : customRoot;
    }

    public string RootDirectory { get; }
    public string DataDirectory => Path.Combine(RootDirectory, "Data");
    public string DatabaseFilePath => Path.Combine(DataDirectory, "memodesk.db");
    public string AttachmentsDirectory => Path.Combine(RootDirectory, "Attachments");
    public string ImagesDirectory => Path.Combine(AttachmentsDirectory, "Images");
    public string FilesDirectory => Path.Combine(AttachmentsDirectory, "Files");
    public string BackupsDirectory => Path.Combine(RootDirectory, "Backups");
    public string LogsDirectory => Path.Combine(RootDirectory, "Logs");
    public string CacheDirectory => Path.Combine(RootDirectory, "Cache");
    public string SettingsDirectory => Path.Combine(RootDirectory, "Settings");
    public string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(AttachmentsDirectory);
        Directory.CreateDirectory(ImagesDirectory);
        Directory.CreateDirectory(FilesDirectory);
        Directory.CreateDirectory(BackupsDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(SettingsDirectory);
    }
}
