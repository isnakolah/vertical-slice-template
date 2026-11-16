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
        var salt = new byte[SaltSize];

        using var rng = RandomNumberGenerator.Create();

        rng.GetBytes(salt);

        var key = KeyDerivation.Pbkdf2(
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
        var parts = hashedPassword.Split('.', 3);

        if (parts.Length != 3) return false;

        var iterations = Convert.ToInt32(parts[0]);
        var salt = Convert.FromBase64String(parts[1]);
        var expectedKey = Convert.FromBase64String(parts[2]);

        var actualKey = KeyDerivation.Pbkdf2(
            password: password,
            salt: salt,
            prf: KeyDerivationPrf.HMACSHA256,
            iterationCount: iterations,
            numBytesRequested: expectedKey.Length);

        return CryptographicOperations.FixedTimeEquals(actualKey, expectedKey);
    }
}