using System.Text;

namespace Nlock.Crypto.RecoveryKey;

public static class CrockfordBase32
{
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public static string Encode(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return string.Empty;
        }

        var output = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                output.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }

        if (bits > 0)
        {
            output.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return output.ToString();
    }

    public static byte[] Decode(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var cleaned = Normalize(text);
        var buffer = 0;
        var bits = 0;
        var bytes = new List<byte>(cleaned.Length * 5 / 8);
        foreach (var c in cleaned)
        {
            var value = DecodeChar(c);
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)((buffer >> bits) & 0xFF));
            }
        }

        return bytes.ToArray();
    }

    public static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var raw in text.Trim().ToUpperInvariant())
        {
            if (raw is '-' or '_' || char.IsWhiteSpace(raw))
            {
                continue;
            }

            var c = raw switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                _ => raw
            };
            sb.Append(c);
        }

        return sb.ToString();
    }

    private static int DecodeChar(char c)
    {
        var index = Alphabet.IndexOf(c);
        if (index < 0)
        {
            throw new FormatException($"Invalid Crockford Base32 character '{c}'.");
        }

        return index;
    }
}
