namespace Nlock.Platform.Attributes;

public interface IAttributeStore
{
    FileAttributes Get(string path);

    /// <summary>
    /// Replaces the attribute set. Callers must read-modify-write because
    /// <see cref="File.SetAttributes"/> replaces rather than ORs bits.
    /// </summary>
    void Set(string path, FileAttributes attributes);

    void OrHideAndSystem(string path);

    void Restore(string path, FileAttributes original);
}
