using System.Text.Json;
using Nlock.Platform.Paths;

namespace Nlock.Setup.Uninstall;

/// <summary>
/// Resolves the recovery and data folders the uninstaller must restore from.
/// Reads the saved recovery folder from config without loading Nlock.App.
/// </summary>
public static class SetupFolders
{
    public static string ResolveDataFolder(string? dataFolder) =>
        Path.GetFullPath(string.IsNullOrWhiteSpace(dataFolder)
            ? KnownFolders.DefaultDataDirectory
            : dataFolder);

    public static string ResolveRecoveryFolder(string dataFolder, string? recoveryFolder)
    {
        if (!string.IsNullOrWhiteSpace(recoveryFolder))
        {
            return Path.GetFullPath(recoveryFolder);
        }

        var saved = TryReadSavedRecoveryFolder(dataFolder);
        if (!string.IsNullOrWhiteSpace(saved))
        {
            return Path.GetFullPath(saved);
        }

        return Path.GetFullPath(KnownFolders.DefaultRecoveryDirectory);
    }

    /// <summary>
    /// True when config.json exists but cannot be read. Uninstall must abort:
    /// looking in the default folder could miss a user-chosen recovery folder
    /// and leave Quick Lock folders locked.
    /// </summary>
    public static bool ConfigUnreadable(string dataFolder, out string error)
    {
        error = string.Empty;
        var configPath = ConfigPath(dataFolder);
        if (!File.Exists(configPath))
        {
            return false;
        }

        try
        {
            _ = ReadSavedRecoveryFolder(configPath);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            error = "Nlock config is unreadable: " + ex.Message;
            return true;
        }
    }

    private static string? TryReadSavedRecoveryFolder(string dataFolder)
    {
        var configPath = ConfigPath(dataFolder);
        if (!File.Exists(configPath))
        {
            return null;
        }

        return ReadSavedRecoveryFolder(configPath);
    }

    private static string? ReadSavedRecoveryFolder(string configPath)
    {
        using var stream = File.OpenRead(configPath);
        using var document = JsonDocument.Parse(stream);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Config JSON is not an object.");
        }

        if (document.RootElement.TryGetProperty("RecoveryFolder", out var pascal)
            && pascal.ValueKind == JsonValueKind.String)
        {
            return pascal.GetString();
        }

        if (document.RootElement.TryGetProperty("recoveryFolder", out var camel)
            && camel.ValueKind == JsonValueKind.String)
        {
            return camel.GetString();
        }

        return null;
    }

    private static string ConfigPath(string dataFolder) =>
        Path.Combine(dataFolder, "settings", "config.json");
}
