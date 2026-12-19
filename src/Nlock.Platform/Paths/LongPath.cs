namespace Nlock.Platform.Paths;

/// <summary>
/// Converts paths to the Windows <c>\\?\</c> long-path form. On non-Windows hosts the
/// full path is returned unchanged so engine tests can still run.
/// </summary>
public static class LongPath
{
    public const string Prefix = @"\\?\";
    public const string UncPrefix = @"\\?\UNC\";

    public static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var full = Path.GetFullPath(path);
        if (!OperatingSystem.IsWindows())
        {
            return full;
        }

        if (full.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return full;
        }

        if (full.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return UncPrefix + full[2..];
        }

        return Prefix + full;
    }

    public static string WithoutPrefix(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.StartsWith(UncPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return @"\\" + path[UncPrefix.Length..];
        }

        if (path.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return path[Prefix.Length..];
        }

        return path;
    }
}
