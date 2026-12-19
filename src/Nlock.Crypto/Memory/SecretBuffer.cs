using System.Security.Cryptography;

namespace Nlock.Crypto.Memory;

public static class SecretBuffer
{
    public static void Zero(byte[]? buffer)
    {
        if (buffer is { Length: > 0 })
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    public static void Zero(Span<byte> buffer) => CryptographicOperations.ZeroMemory(buffer);
}
