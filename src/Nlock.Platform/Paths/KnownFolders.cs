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
}
