using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using Nlock.Crypto.Memory;

namespace Nlock.Crypto.Password;

public static class Argon2idKdf
{
    public static byte[] Derive(string password, byte[] salt, KdfParameters parameters)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentNullException.ThrowIfNull(parameters);

        if (!string.Equals(parameters.Algorithm, KdfParameters.Argon2id, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only Argon2id is supported.");
        }

        var passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            using var argon2 = new Argon2id(passwordBytes)
            {
                Salt = salt,
                DegreeOfParallelism = parameters.Parallelism,
                MemorySize = parameters.MemoryKiB,
                Iterations = parameters.Iterations
            };
            return argon2.GetBytes(parameters.OutputBytes);
        }
        finally
        {
            SecretBuffer.Zero(passwordBytes);
        }
    }

    public static byte[] NewSalt(KdfParameters parameters) =>
        RandomNumberGenerator.GetBytes(parameters.SaltBytes);
}
