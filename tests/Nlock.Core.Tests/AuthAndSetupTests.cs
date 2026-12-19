using Nlock.Core.Auth;
using Nlock.Crypto.Password;
using Nlock.Crypto.RecoveryKey;
using Nlock.Journal.Schema;
using Nlock.Platform.Paths;

namespace Nlock.Core.Tests;

public class AuthAndSetupTests
{
    [Fact]
    public void WrongAttemptsAreThrottled_AndTheCountSurvivesARestart()
    {
        using var t = new TestEngine();
        t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        for (var i = 0; i < 3; i++)
        {
            Assert.Throws<UnauthorizedAccessException>(() => t.Engine.UnlockWithPassword(t.Folder, "wrong"));
        }

        using var restarted = t.NewEngine();
        var ex = Assert.Throws<AuthThrottledException>(() => restarted.UnlockWithPassword(t.Folder, TestEngine.Password));
        Assert.True(ex.RetryAfter > TimeSpan.Zero);
    }

    [Fact]
    public void ThrottleWindowGrowsAndClearsOnSuccess()
    {
        var path = Path.Combine(Path.GetTempPath(), "nlock-th-" + Guid.NewGuid().ToString("N"), "auth.json");
        var now = DateTimeOffset.UtcNow;
        var throttle = new AuthThrottle(path, () => now);
        for (var i = 0; i < 4; i++)
        {
            throttle.RecordFailure();
        }

        Assert.Throws<AuthThrottledException>(throttle.EnsureAllowed);
        now += AuthThrottle.WaitAfter(4);
        throttle.EnsureAllowed();
        throttle.RecordSuccess();
        Assert.Equal(0, throttle.Failures);
        Assert.Equal(TimeSpan.Zero, AuthThrottle.WaitAfter(2));
        Assert.Equal(TimeSpan.FromSeconds(300), AuthThrottle.WaitAfter(50));
    }

    [Fact]
    public void KeyFileCanBePasswordProtected()
    {
        using var t = new TestEngine(openGate: false);
        var first = t.Engine.BeginFirstRun(TestEngine.Password, t.KeyPath, t.Recovery, keyFilePassword: "file-pass");
        Assert.Contains("argon2id-aesgcm", File.ReadAllText(t.KeyPath));
        Assert.Throws<InvalidOperationException>(() => t.Engine.ConfirmRecoveryFile(t.KeyPath));
        t.Engine.ConfirmRecoveryFile(t.KeyPath, "file-pass");
        t.Engine.ConfirmRecoveryCode(first.RecoveryCode);
        Assert.True(t.Engine.GateOpen);
        Assert.DoesNotContain(first.Warnings, w => w.Contains("not password-protected", StringComparison.Ordinal));
    }

    [Fact]
    public void SetupWarnsAboutAnUnprotectedKeyFileOnTheSameDrive()
    {
        using var t = new TestEngine(openGate: false);
        var first = t.Engine.BeginFirstRun(TestEngine.Password, t.KeyPath, t.Recovery);
        Assert.Contains(first.Warnings, w => w.Contains("not password-protected", StringComparison.Ordinal));
        Assert.Contains(first.Warnings, w => w.Contains("same drive", StringComparison.Ordinal));
    }

    [Fact]
    public void DefaultRecoveryFolderIsNotInDocuments()
    {
        Assert.Equal(Path.Combine(KnownFolders.UserProfile, "Nlock Recovery"), KnownFolders.DefaultRecoveryDirectory);
    }

    [Fact]
    public void OversizedOrWeakKdfParametersAreRefusedBeforeDerivation()
    {
        var huge = new KdfParameters(KdfParameters.Argon2id, MemoryKiB: 64 * 1024 * 1024, Iterations: 3, Parallelism: 4, SaltBytes: 16, OutputBytes: 32);
        var wrap = new WrappedSecret { Kdf = huge, SaltBase64 = Convert.ToBase64String(new byte[16]), CiphertextBase64 = Convert.ToBase64String(new byte[60]) };
        Assert.Throws<InvalidOperationException>(() => PasswordWrap.Unwrap("pw", wrap));

        var weak = PasswordWrap.Wrap("pw", new byte[32], KdfParameters.Testing);
        Assert.Throws<InvalidOperationException>(() => PasswordWrap.Unwrap("pw", weak));
        Assert.Equal(32, PasswordWrap.Unwrap("pw", weak, KdfParameters.Testing).Length);
    }

    [Fact]
    public void KeyFileWithBadNumbersIsRejectedCleanly()
    {
        var text = "NLOCKKEY1\nversion: 1\nprotection: argon2id-aesgcm\nkdf-memory-kib: lots\nkdf-iterations: 3\nkdf-parallelism: 4\nsalt: AAAA\nwrap: AAAA\n";
        Assert.Throws<InvalidDataException>(() => RecoveryKeyFile.Read(text, "pw"));
    }

    [Fact]
    public void RecoveryCodeAcceptsLineBreaksTabsAndUnderscores()
    {
        var key = RecoveryKeyFile.Generate();
        var code = RecoveryCode.Format(key);
        var messy = code.Replace("-", "\n", StringComparison.Ordinal).Insert(10, "\t").Insert(20, "_").ToLowerInvariant();
        Assert.Equal(key, RecoveryCode.Parse(messy));
    }
}
