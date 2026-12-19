namespace Nlock.Crypto.Dpapi;

public interface ISecretProtector
{
    bool IsNativeDpapi { get; }

    byte[] Protect(byte[] plaintext);

    byte[] Unprotect(byte[] ciphertext);
}
