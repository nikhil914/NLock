using Nlock.Crypto.Password;
using Nlock.Crypto.RecoveryKey;

namespace Nlock.Crypto.Tests;

public class Argon2AndWrapTests
{
    [Fact]
    public void Argon2id_WrapUnwrap_RoundTrips()
    {
        var secret = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var wrap = PasswordWrap.Wrap("correct horse", secret, KdfParameters.Testing);
        var opened = PasswordWrap.Unwrap("correct horse", wrap, KdfParameters.Testing);
        Assert.Equal(secret, opened);
    }

    [Fact]
    public void WrongPassword_FailsClosed()
    {
        var secret = new byte[32];
        var wrap = PasswordWrap.Wrap("right", secret, KdfParameters.Testing);
        Assert.Throws<UnauthorizedAccessException>(() => PasswordWrap.Unwrap("wrong", wrap, KdfParameters.Testing));
    }

    [Fact]
    public void RecoveryWrap_RoundTrips_AndRejectsWrongKey()
    {
        var recovery = RecoveryKeyFile.Generate();
        var secret = RecoveryKeyFile.Generate();
        var wrap = RecoveryWrap.Wrap(recovery, secret);
        Assert.Equal(secret, RecoveryWrap.Unwrap(recovery, wrap));
        Assert.Throws<UnauthorizedAccessException>(() => RecoveryWrap.Unwrap(RecoveryKeyFile.Generate(), wrap));
    }

    [Fact]
    public void KdfDowngrade_IsRejected()
    {
        var weak = KdfParameters.Testing with { MemoryKiB = 1024 };
        Assert.Throws<InvalidOperationException>(() => weak.RejectIfDowngrade(KdfParameters.Testing));
    }
}
