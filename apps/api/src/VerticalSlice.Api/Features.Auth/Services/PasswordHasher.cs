using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;

namespace VerticalSlice.Api;

public sealed class PasswordHasher : IPasswordHasherService
{
    private const int SaltSize = 16;    // 128 bits
    private const int KeySize = 32;     // 256 bits
    private const int Iterations = 100_000;

    /// <inheritdoc />
    public string HashPassword(string password)
    {
        byte[] salt = new byte[SaltSize];

        using RandomNumberGenerator rng = RandomNumberGenerator.Create();

        rng.GetBytes(salt);

        byte[] key = KeyDerivation.Pbkdf2(
            password: password,
            salt: salt,
            prf: KeyDerivationPrf.HMACSHA256,
            iterationCount: Iterations,
            numBytesRequested: KeySize);

        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    /// <inheritdoc />
    public bool VerifyPassword(string hashedPassword, string password)
    {
        string[] parts = hashedPassword.Split('.', 3);

        // A stored hash that isn't in this format, such as the empty one of an account created through a provider,
        // matches no password. Parsed without exceptions, so a bad row can't turn a sign-in into a 500.
        if (parts.Length != 3
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int iterations)
            || iterations <= 0
            || !TryFromBase64(parts[1], out byte[] salt)
            || !TryFromBase64(parts[2], out byte[] expectedKey)
            || expectedKey.Length == 0)
            return false;

        byte[] actualKey = KeyDerivation.Pbkdf2(
            password: password,
            salt: salt,
            prf: KeyDerivationPrf.HMACSHA256,
            iterationCount: iterations,
            numBytesRequested: expectedKey.Length);

        return CryptographicOperations.FixedTimeEquals(actualKey, expectedKey);
    }

    private static bool TryFromBase64(string value, out byte[] bytes)
    {
        byte[] buffer = new byte[value.Length];

        if (!Convert.TryFromBase64String(value, buffer, out int written))
        {
            bytes = [];
            return false;
        }

        bytes = buffer[..written];
        return true;
    }
}