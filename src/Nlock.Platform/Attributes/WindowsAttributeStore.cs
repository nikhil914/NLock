using Nlock.Platform.Paths;

namespace Nlock.Platform.Attributes;

public sealed class WindowsAttributeStore : IAttributeStore
{
    public FileAttributes Get(string path) => File.GetAttributes(LongPath.Normalize(path));

    public void Set(string path, FileAttributes attributes) =>
        File.SetAttributes(LongPath.Normalize(path), attributes);

    public void OrHideAndSystem(string path)
    {
        var current = Get(path);
        Set(path, current | FileAttributes.Hidden | FileAttributes.System);
    }

    public void Restore(string path, FileAttributes original)
    {
        // attrib documents that Hidden/System must be cleared before other bits can change.
        var current = Get(path);
        var cleared = current & ~FileAttributes.Hidden & ~FileAttributes.System;
        Set(path, cleared == 0 ? FileAttributes.Normal : cleared);
        Set(path, original == 0 ? FileAttributes.Normal : original);
    }
}
