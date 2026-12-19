namespace Nlock.Vault;

/// <summary>
/// Phase 2 placeholder. Deep Lock vaults ship in Phase 3.
/// </summary>
public sealed class VaultEngine
{
    public const string NotAvailableMessage =
        "Deep Lock is not available in this build. Vaulting ships in Phase 3.";

    public bool IsAvailable => false;

    public void Refuse() => throw new InvalidOperationException(NotAvailableMessage);

    public void SweepWorkingTrees(string dataDirectory)
    {
        var work = Path.Combine(dataDirectory, "work");
        if (!Directory.Exists(work))
        {
            return;
        }

        // Phase 2 has no vaults. Leave any unexpected tree in place and do not delete plaintext.
    }
}
