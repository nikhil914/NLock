using System.Security.Cryptography;
using System.Text;

namespace Nlock.Crypto.RecoveryKey;

/// <summary>
/// Human-readable recovery code: <c>NLOCK-</c> plus grouped Crockford Base32 of the
/// 32-byte key and a checksum group. Typos fail closed.
/// </summary>
public static class RecoveryCode
{
    public const string Prefix = "NLOCK";
    public const int GroupSize = 4;

    public static string Format(ReadOnlySpan<byte> key)
    {
        if (key.Length != 32)
        {
            throw new ArgumentException("Recovery key must be 32 bytes.", nameof(key));
        }

        var payload = CrockfordBase32.Encode(key);
        var checksum = ChecksumGroup(key);
        var grouped = Group(payload + checksum);
        return Prefix + "-" + grouped;
    }

    public static byte[] Parse(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var trimmed = code.Trim();
        if (trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[Prefix.Length..];
        }

        var normalized = CrockfordBase32.Normalize(trimmed);

        if (normalized.Length < 8)
        {
            throw new FormatException("Recovery code is truncated.");
        }

        var checksum = normalized[^4..];
        var payload = normalized[..^4];
        byte[] key;
        try
        {
            key = CrockfordBase32.Decode(payload);
        }
        catch (FormatException ex)
        {
            throw new FormatException("Recovery code contains invalid characters.", ex);
        }

        if (key.Length < 32)
        {
            throw new FormatException("Recovery code is truncated.");
        }

        if (key.Length > 32)
        {
            key = key[..32];
        }

        var expected = ChecksumGroup(key);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(checksum)))
        {
            throw new FormatException("Recovery code checksum failed.");
        }

        return key;
    }

    public static bool TryParse(string code, out byte[] key)
    {
        try
        {
            key = Parse(code);
            return true;
        }
        catch (Exception)
        {
            key = [];
            return false;
        }
    }

    private static string ChecksumGroup(ReadOnlySpan<byte> key)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(key, hash);
        var encoded = CrockfordBase32.Encode(hash[..3]);
        return encoded.Length >= 4 ? encoded[..4] : encoded.PadRight(4, '0');
    }

    private static string Group(string text)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (i > 0 && i % GroupSize == 0)
            {
                sb.Append('-');
            }

            sb.Append(text[i]);
        }

        return sb.ToString();
    }
}
