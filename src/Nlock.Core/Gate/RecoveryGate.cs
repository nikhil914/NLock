using System.Security.Cryptography;
using System.Text.Json;
using Nlock.Crypto.RecoveryKey;
using Nlock.Platform.Io;

namespace Nlock.Core.Gate;

public sealed class RecoveryGate
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _configPath;

    public RecoveryGate(string configPath)
    {
        _configPath = configPath;
    }

    public string ConfigPath => _configPath;

    public EngineConfig Load()
    {
        if (!File.Exists(_configPath))
        {
            return new EngineConfig();
        }

        return JsonSerializer.Deserialize<EngineConfig>(DurableFile.ReadAllText(_configPath), JsonOptions)
            ?? new EngineConfig();
    }

    public void Save(EngineConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        DurableFile.WriteAllText(_configPath, JsonSerializer.Serialize(config, JsonOptions));
    }

    public void EnsureOpen()
    {
        var config = Load();
        if (!config.GateOpen)
        {
            throw new InvalidOperationException(
                "Nothing may lock until the recovery key file and recovery code are confirmed.");
        }
    }

    public static bool HashMatches(byte[] key, string? hashHex)
    {
        if (string.IsNullOrWhiteSpace(hashHex))
        {
            return false;
        }

        var actual = Convert.ToHexString(RecoveryKeyFile.Hash(key));
        return CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(actual),
            Convert.FromHexString(hashHex));
    }
}
