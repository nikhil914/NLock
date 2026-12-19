namespace Nlock.App.Services;

public static class UiCopy
{
    public const string QuickLockLimit =
        "Quick Lock hides this folder and denies ordinary access on this PC. It does not encrypt files. Any Administrator account on this PC can still open it.";

    public const string HiddenExplorerLimit =
        "Hidden from Explorer unless protected operating system files are shown.";

    public const string SearchCacheLimit =
        "Names or previews indexed before the lock may still appear in Search, Recent, jump lists, or thumbnails.";

    public const string DeepLockUnavailable =
        "Deep Lock encrypts files with AES-256-GCM. It is not available in this build. Vaulting ships in Phase 3.";

    public const string DeepLockLimit =
        "Deep Lock encrypts files with AES-256-GCM. Keep your recovery key. Without the password or recovery key, Nlock cannot restore the files.";

    public const string GateClosed =
        "Nothing locks until you confirm both the recovery key file and the recovery code.";

    public const string RecoveryNotStored =
        "Nlock does not store the recovery key. Keep the .key file and the recovery code offline.";
}
