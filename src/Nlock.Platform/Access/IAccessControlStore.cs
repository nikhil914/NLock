namespace Nlock.Platform.Access;

public interface IAccessControlStore
{
    bool IsNativeWindowsAcl { get; }

    AccessSnapshot Capture(string path);

    IReadOnlyList<AccessSnapshot> CaptureTree(string rootPath);

    void ApplyLockDacl(string path, bool isDirectory);

    void ApplyLockDaclTree(string rootPath);

    void Restore(AccessSnapshot snapshot);

    void RestoreTree(IReadOnlyList<AccessSnapshot> snapshots);

    bool LooksLocked(string path);
}
