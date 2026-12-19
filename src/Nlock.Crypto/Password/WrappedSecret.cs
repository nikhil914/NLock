namespace Nlock.Crypto.Password;

public sealed class WrappedSecret
{
    public required KdfParameters Kdf { get; init; }
    public required string SaltBase64 { get; init; }
    public required string CiphertextBase64 { get; init; }
}
