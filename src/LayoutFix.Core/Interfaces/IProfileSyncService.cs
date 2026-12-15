using LayoutFix.Core.Models;

namespace LayoutFix.Core.Interfaces;

public readonly record struct ProfileSyncResult(
    bool Succeeded,
    bool SettingsChanged,
    string StatusCode);

public interface IProfileSyncService
{
    void ExportToFile(string filePath, AppSettings settings);
    bool ImportFromFile(string filePath, AppSettings target, bool mergeCollections = true);
    ProfileSyncResult TrySyncWithFolder(AppSettings settings, bool forceMerge = false);
}
