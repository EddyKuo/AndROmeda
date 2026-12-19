// PBKDF2-HMAC-SHA256, 16-byte salt (docs/2-dev/22-server/227-csharp-server-prd.md §3.2 #16).
using System.Security.Cryptography;

namespace RoServer.Bootstrap.Login;

public static class PasswordHasher
{
    public const int SaltBytes = 16;
    public const int HashBytes = 32;

    public static (byte[] Hash, byte[] Salt) Hash(string password, int iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return (Derive(password, salt, iterations), salt);
    }

    public static bool Verify(string password, byte[] hash, byte[] salt, int iterations) =>
        CryptographicOperations.FixedTimeEquals(Derive(password, salt, iterations), hash);

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashBytes);
}
