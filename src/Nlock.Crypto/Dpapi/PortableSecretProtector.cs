using System.Security.Cryptography;
using Nlock.Crypto.Aes;

namespace Nlock.Crypto.Dpapi;

/// <summary>
/// Linux/dev stand-in for DPAPI. Uses a local 32-byte key file. This is not DPAPI
/// and is never the shipping Windows protector.
/// </summary>
public sealed class PortableSecretProtector : ISecretProtector
{
    private readonly byte[] _key;

    public PortableSecretProtector(string keyFilePath)
    {
        var directory = Path.GetDirectoryName(keyFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (File.Exists(keyFilePath))
        {
            _key = File.ReadAllBytes(keyFilePath);
        }
        else
        {
            _key = RandomNumberGenerator.GetBytes(32);
            File.WriteAllBytes(keyFilePath, _key);
        }

        if (_key.Length != 32)
        {
            throw new InvalidDataException("Portable protector key is invalid.");
        }
    }

    public bool IsNativeDpapi => false;

    public byte[] Protect(byte[] plaintext) => AesGcmBox.Seal(_key, plaintext, "nlock-portable-protect"u8);

    public byte[] Unprotect(byte[] ciphertext) => AesGcmBox.Open(_key, ciphertext, "nlock-portable-protect"u8);

    public static ISecretProtector CreateDefault(string dataDirectory)
    {
        if (OperatingSystem.IsWindows())
        {
            return CreateWindowsProtector();
        }

        return new PortableSecretProtector(Path.Combine(dataDirectory, "keys", "portable-protect.key"));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static ISecretProtector CreateWindowsProtector() => new WindowsDpapiProtector();
}
