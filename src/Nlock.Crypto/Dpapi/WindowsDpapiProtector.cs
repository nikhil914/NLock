using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Nlock.Crypto.Dpapi;

/// <summary>
/// DPAPI CurrentUser wrap. Never uses LocalMachine scope.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsDpapiProtector : ISecretProtector
{
    public bool IsNativeDpapi => true;

    public byte[] Protect(byte[] plaintext) =>
        ProtectedData.Protect(plaintext, optionalEntropy: null, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] ciphertext) =>
        ProtectedData.Unprotect(ciphertext, optionalEntropy: null, DataProtectionScope.CurrentUser);
}
