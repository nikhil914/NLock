using System.Security.Cryptography;
using System.Text;
using Nlock.Crypto.Aes;
using Nlock.Crypto.Memory;
using Nlock.Crypto.Password;

namespace Nlock.Crypto.RecoveryKey;

public static class RecoveryKeyFile
{
    public const string Magic = "NLOCKKEY1";
    public const string DefaultFileName = "Nlock-Recovery.key";

    public static byte[] Generate() => RandomNumberGenerator.GetBytes(32);

    public static string WriteUnprotected(ReadOnlySpan<byte> key)
    {
        if (key.Length != 32)
        {
            throw new ArgumentException("Recovery key must be 32 bytes.", nameof(key));
        }

        var sb = new StringBuilder();
        sb.AppendLine(Magic);
        sb.AppendLine("version: 1");
        sb.AppendLine("protection: none");
        sb.Append("key: ");
        sb.AppendLine(Convert.ToBase64String(key));
        return sb.ToString();
    }

    public static string WritePasswordProtected(ReadOnlySpan<byte> key, string password, KdfParameters parameters)
    {
        var wrap = PasswordWrap.Wrap(password, key, parameters);
        var sb = new StringBuilder();
        sb.AppendLine(Magic);
        sb.AppendLine("version: 1");
        sb.AppendLine("protection: argon2id-aesgcm");
        sb.Append("kdf-memory-kib: ");
        sb.AppendLine(wrap.Kdf.MemoryKiB.ToString());
        sb.Append("kdf-iterations: ");
        sb.AppendLine(wrap.Kdf.Iterations.ToString());
        sb.Append("kdf-parallelism: ");
        sb.AppendLine(wrap.Kdf.Parallelism.ToString());
        sb.Append("salt: ");
        sb.AppendLine(wrap.SaltBase64);
        sb.Append("wrap: ");
        sb.AppendLine(wrap.CiphertextBase64);
        return sb.ToString();
    }

    public static byte[] Read(string contents, string? password = null, KdfParameters? minimum = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contents);
        var map = Parse(contents);
        if (!map.TryGetValue("protection", out var protection))
        {
            throw new InvalidDataException("Recovery key file is missing protection.");
        }

        if (protection == "none")
        {
            var key = Convert.FromBase64String(Require(map, "key"));
            if (key.Length != 32)
            {
                throw new InvalidDataException("Recovery key file does not contain a 32-byte key.");
            }

            return key;
        }

        if (protection == "argon2id-aesgcm")
        {
            if (string.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException("This recovery key file is password-protected.");
            }

            var wrap = new WrappedSecret
            {
                Kdf = new KdfParameters(
                    KdfParameters.Argon2id,
                    RequireInt(map, "kdf-memory-kib"),
                    RequireInt(map, "kdf-iterations"),
                    RequireInt(map, "kdf-parallelism"),
                    SaltBytes: 16,
                    OutputBytes: 32),
                SaltBase64 = Require(map, "salt"),
                CiphertextBase64 = Require(map, "wrap")
            };
            return PasswordWrap.Unwrap(password, wrap, minimum);
        }

        throw new InvalidDataException($"Unknown recovery key protection '{protection}'.");
    }

    public static byte[] Hash(ReadOnlySpan<byte> key) => SHA256.HashData(key);

    private static Dictionary<string, string> Parse(string contents)
    {
        var lines = contents.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != Magic)
        {
            throw new InvalidDataException("Not an Nlock recovery key file.");
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var idx = line.IndexOf(':');
            if (idx <= 0)
            {
                continue;
            }

            map[line[..idx].Trim()] = line[(idx + 1)..].Trim();
        }

        return map;
    }

    private static int RequireInt(Dictionary<string, string> map, string key) =>
        int.TryParse(Require(map, key), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new InvalidDataException($"Recovery key file has an invalid '{key}'.");

    private static string Require(Dictionary<string, string> map, string key) =>
        map.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidDataException($"Recovery key file is missing '{key}'.");
}
