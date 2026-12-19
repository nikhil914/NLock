namespace Nlock.Platform.Paths;

public static class KnownFolders
{
    public static string LocalAppData =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static string Documents =>
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public static string UserProfile =>
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string DefaultDataDirectory => Path.Combine(LocalAppData, "Nlock");

    public static string DefaultRecoveryDirectory => Path.Combine(Documents, "Nlock Recovery");

    public static string DefaultVaultDirectory => Path.Combine(Documents, "Nlock Vaults");

    /// <summary>
    /// Roots of folders kept in sync by cloud clients. Locking inside them breaks sync
    /// and can push the lock state to other devices.
    /// </summary>
    public static IReadOnlyList<string> CloudSyncRoots
    {
        get
        {
            var roots = new List<string>();
            foreach (var variable in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            {
                var value = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    roots.Add(value);
                }
            }

            var profile = UserProfile;
            if (!string.IsNullOrWhiteSpace(profile))
            {
                foreach (var name in new[] { "Dropbox", "Google Drive", "iCloudDrive", "Box" })
                {
                    roots.Add(Path.Combine(profile, name));
                }
            }

            return roots;
        }
    }
}
