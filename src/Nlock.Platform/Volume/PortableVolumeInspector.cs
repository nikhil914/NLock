using Nlock.Platform.Paths;

namespace Nlock.Platform.Volume;

/// <summary>
/// Linux/dev host: reports ACL-capable so engine tests can exercise Quick Lock.
/// Real NTFS detection is Windows-only.
/// </summary>
public sealed class PortableVolumeInspector : IVolumeInspector
{
    public VolumeInfo Inspect(string path)
    {
        var full = Path.GetFullPath(LongPath.WithoutPrefix(path));
        var root = Path.GetPathRoot(full) ?? "/";
        return new VolumeInfo(root, "portable", SupportsAcls: true, Serial: 1);
    }
}
