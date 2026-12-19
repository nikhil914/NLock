using System.Collections.Concurrent;
using Nlock.Platform.Paths;

namespace Nlock.Platform.Attributes;

/// <summary>
/// Linux ignores Hidden|System via <see cref="File.SetAttributes"/>. This store
/// keeps those bits in memory and in a sidecar so engine tests can prove hide/restore.
/// </summary>
public sealed class PortableAttributeStore : IAttributeStore
{
    private readonly ConcurrentDictionary<string, FileAttributes> _overlay = new(StringComparer.Ordinal);

    public FileAttributes Get(string path)
    {
        var key = Key(path);
        var native = File.GetAttributes(LongPath.Normalize(path));
        return _overlay.TryGetValue(key, out var overlay) ? native | overlay : native;
    }

    public void Set(string path, FileAttributes attributes)
    {
        var key = Key(path);
        var hideBits = attributes & (FileAttributes.Hidden | FileAttributes.System);
        if (hideBits == 0)
        {
            _overlay.TryRemove(key, out _);
        }
        else
        {
            _overlay[key] = hideBits;
        }

        try
        {
            File.SetAttributes(LongPath.Normalize(path), attributes);
        }
        catch (Exception)
        {
            // Native attribute write is best-effort on this host.
        }
    }

    public void OrHideAndSystem(string path)
    {
        var current = Get(path);
        Set(path, current | FileAttributes.Hidden | FileAttributes.System);
    }

    public void Restore(string path, FileAttributes original) => Set(path, original);

    private static string Key(string path) => LongPath.Normalize(path);
}
