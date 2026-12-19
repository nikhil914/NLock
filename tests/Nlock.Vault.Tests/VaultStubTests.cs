using Nlock.Vault;

namespace Nlock.Vault.Tests;

public class VaultStubTests
{
    [Fact]
    public void DeepLock_IsRefusedUntilPhase3()
    {
        var vault = new VaultEngine();
        Assert.False(vault.IsAvailable);
        var ex = Assert.Throws<InvalidOperationException>(vault.Refuse);
        Assert.Contains("Phase 3", ex.Message);
    }
}
