namespace Nlock.Crypto.Password;

public sealed record KdfParameters(
    string Algorithm,
    int MemoryKiB,
    int Iterations,
    int Parallelism,
    int SaltBytes,
    int OutputBytes)
{
    public const string Argon2id = "argon2id";

    /// <summary>RFC 9106 memory-constrained desktop starting point from the approved design.</summary>
    public static KdfParameters Production { get; } = new(Argon2id, MemoryKiB: 65536, Iterations: 3, Parallelism: 4, SaltBytes: 16, OutputBytes: 32);

    /// <summary>Reduced cost for unit tests only. Never used as a stored production default.</summary>
    public static KdfParameters Testing { get; } = new(Argon2id, MemoryKiB: 8192, Iterations: 1, Parallelism: 1, SaltBytes: 16, OutputBytes: 32);

    /// <summary>Upper bounds, so a tampered config or key file can't exhaust memory or time.</summary>
    public const int MaxMemoryKiB = 1024 * 1024;
    public const int MaxIterations = 20;
    public const int MaxParallelism = 64;

    public void RejectIfOutOfRange(KdfParameters minimum)
    {
        RejectIfDowngrade(minimum);
        if (MemoryKiB > MaxMemoryKiB || Iterations > MaxIterations || Parallelism > MaxParallelism
            || OutputBytes != 32 || SaltBytes > 64)
        {
            throw new InvalidOperationException("KDF parameters are out of range.");
        }
    }

    public void RejectIfDowngrade(KdfParameters storedMinimum)
    {
        if (!string.Equals(Algorithm, Argon2id, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("KDF downgrade rejected: only Argon2id is accepted.");
        }

        if (MemoryKiB < storedMinimum.MemoryKiB
            || Iterations < storedMinimum.Iterations
            || Parallelism < 1
            || OutputBytes < storedMinimum.OutputBytes
            || SaltBytes < storedMinimum.SaltBytes)
        {
            throw new InvalidOperationException("KDF downgrade rejected.");
        }
    }
}
