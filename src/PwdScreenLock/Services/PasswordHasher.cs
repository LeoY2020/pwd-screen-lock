using System.Security.Cryptography;
using PwdScreenLock.Models;

namespace PwdScreenLock.Services;

public static class PasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public static void SetPassword(AppSettings settings, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Hash(password, salt, settings.PasswordIterations);
        settings.PasswordSalt = Convert.ToBase64String(salt);
        settings.PasswordHash = Convert.ToBase64String(hash);
    }

    public static void ClearPassword(AppSettings settings)
    {
        settings.PasswordHash = null;
        settings.PasswordSalt = null;
    }

    public static bool Verify(AppSettings settings, string password)
    {
        if (!settings.HasPassword)
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(settings.PasswordSalt!);
            var expected = Convert.FromBase64String(settings.PasswordHash!);
            var actual = Hash(password, salt, settings.PasswordIterations);
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch
        {
            return false;
        }
    }

    private static byte[] Hash(string password, byte[] salt, int iterations)
    {
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashSize);
    }
}
