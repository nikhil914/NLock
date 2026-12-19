using Nlock.Crypto.Dpapi;

namespace Nlock.Crypto.Tests;

public class DpapiTests
{
    [WindowsOnlyFact]
    public void WindowsOnly_DpapiRoundTrip()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var protector = new WindowsDpapiProtector();
        var secret = new byte[] { 1, 2, 3, 4, 5 };
        var wrapped = protector.Protect(secret);
        Assert.NotEqual(secret, wrapped);
        Assert.Equal(secret, protector.Unprotect(wrapped));
    }
}
