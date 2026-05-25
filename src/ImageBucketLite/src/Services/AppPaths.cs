using System;
using System.IO;

namespace ImageBucketLite.Services;

public static class AppPaths
{
    private const string AppDirectoryName = "ImageBucketLite";
    private const string LinuxAppDirectoryName = "imagebucket-lite";

    public static string SettingsFilePath => Path.Combine(ConfigDirectory, "settings.json");

    public static string ConfigDirectory
    {
        get
        {
            if (OperatingSystem.IsMacOS())
            {
                return Path.Combine(GetUserProfileDirectory(), "Library", "Application Support", AppDirectoryName);
            }

            if (OperatingSystem.IsWindows())
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(GetExistingRoot(appData), AppDirectoryName);
            }

            var xdgConfigHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var configRoot = string.IsNullOrWhiteSpace(xdgConfigHome)
                ? Path.Combine(GetUserProfileDirectory(), ".config")
                : xdgConfigHome;

            return Path.Combine(configRoot, LinuxAppDirectoryName);
        }
    }

    private static string GetExistingRoot(string path)
    {
        return string.IsNullOrWhiteSpace(path)
            ? GetUserProfileDirectory()
            : path;
    }

    private static string GetUserProfileDirectory()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrWhiteSpace(userProfile)
            ? AppContext.BaseDirectory
            : userProfile;
    }
}
