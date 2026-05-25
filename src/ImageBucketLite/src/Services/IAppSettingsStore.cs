using ImageBucketLite.Models;

namespace ImageBucketLite.Services;

public interface IAppSettingsStore
{
    string SettingsFilePath { get; }

    AppSettings Load();

    bool Save(AppSettings settings);
}
