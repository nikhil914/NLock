using Nlock.Crypto.Password;
using Nlock.Crypto.RecoveryKey;

namespace Nlock.Crypto.Tests;

public class RecoveryCodeTests
{
    [Fact]
    public void FormatAndParse_RoundTrip()
    {
        var key = RecoveryKeyFile.Generate();
        var code = RecoveryCode.Format(key);
        Assert.StartsWith("NLOCK-", code);
        Assert.Equal(key, RecoveryCode.Parse(code));
    }

    [Fact]
    public void Typo_FailsClosed()
    {
        var key = RecoveryKeyFile.Generate();
        var code = RecoveryCode.Format(key);
        var chars = code.ToCharArray();
        chars[^1] = chars[^1] == '0' ? '1' : '0';
        Assert.False(RecoveryCode.TryParse(new string(chars), out _));
    }

    [Fact]
    public void KeyFile_RoundTrip()
    {
        var key = RecoveryKeyFile.Generate();
        var text = RecoveryKeyFile.WriteUnprotected(key);
        Assert.Equal(key, RecoveryKeyFile.Read(text));
    }

    [Fact]
    public void PasswordProtectedKeyFile_RoundTrip()
    {
        var key = RecoveryKeyFile.Generate();
        var text = RecoveryKeyFile.WritePasswordProtected(key, "file-pass", KdfParameters.Testing);
        Assert.Equal(key, RecoveryKeyFile.Read(text, "file-pass", KdfParameters.Testing));
        Assert.Throws<UnauthorizedAccessException>(() => RecoveryKeyFile.Read(text, "nope", KdfParameters.Testing));
    }
}
