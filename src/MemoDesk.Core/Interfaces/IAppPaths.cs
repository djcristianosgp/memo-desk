namespace MemoDesk.Core.Interfaces;

public interface IAppPaths
{
    string RootDirectory { get; }
    string DataDirectory { get; }
    string DatabaseFilePath { get; }
    string AttachmentsDirectory { get; }
    string ImagesDirectory { get; }
    string FilesDirectory { get; }
    string BackupsDirectory { get; }
    string LogsDirectory { get; }
    string CacheDirectory { get; }
    string SettingsDirectory { get; }
    string SettingsFilePath { get; }
    void EnsureCreated();
}
