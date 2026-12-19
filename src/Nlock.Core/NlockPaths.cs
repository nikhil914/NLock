using Nlock.Platform.Paths;

namespace Nlock.Core;

public sealed class NlockPaths
{
    public NlockPaths(string? dataDirectory = null, string? recoveryFolder = null)
    {
        DataDirectory = Path.GetFullPath(dataDirectory ?? KnownFolders.DefaultDataDirectory);
        RecoveryFolder = Path.GetFullPath(recoveryFolder ?? KnownFolders.DefaultRecoveryDirectory);
    }

    public string DataDirectory { get; }
    public string RecoveryFolder { get; }
    public string SettingsDirectory => Path.Combine(DataDirectory, "settings");
    public string ConfigPath => Path.Combine(SettingsDirectory, "config.json");
}
