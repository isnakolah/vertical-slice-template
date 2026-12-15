using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api;

/// <inheritdoc/>
public sealed class PasswordHasher(IOptions<PasswordHashingSettings> settings) : IPasswordHasherService
{
    private const int SaltSize = 16;    // 128 bits
    private const int KeySize = 32;     // 256 bits

    // Stands in for a salt when there's no usable hash to check against: the key derived with it is thrown away, only
    // the time spent deriving it matters.
    private static readonly byte[] SimulationSalt = new byte[SaltSize];

    private int Iterations => settings.Value.Iterations;

    /// <inheritdoc />
    public string HashPassword(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] key = Derive(password, salt, Iterations, KeySize);

        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    /// <inheritdoc />
    public PasswordVerification VerifyPassword(string hashedPassword, string password)
    {
        // A stored hash that isn't in this format, such as the empty one of an account created through a provider,
        // matches no password, but still costs a derivation: answering at once would tell a caller that the account
        // exists and has no password.
        if (!TryParse(hashedPassword, out int iterations, out byte[] salt, out byte[] expectedKey))
        {
            SimulateVerification(password);
            return PasswordVerification.Failed;
        }

        byte[] actualKey = Derive(password, salt, iterations, expectedKey.Length);

        if (!CryptographicOperations.FixedTimeEquals(actualKey, expectedKey))
            return PasswordVerification.Failed;

        return NeedsRehash(iterations, expectedKey.Length)
            ? PasswordVerification.SucceededRehashNeeded
            : PasswordVerification.Succeeded;
    }

    /// <inheritdoc />
    public void SimulateVerification(string password) => Derive(password, SimulationSalt, Iterations, KeySize);

    /// <summary>Whether a hash that just matched should be replaced by a new one made with today's settings.</summary>
    /// <param name="storedIterations">The iteration count recorded in the stored hash.</param>
    /// <param name="storedKeySize">The length in bytes of the stored hash's key.</param>
    private bool NeedsRehash(int storedIterations, int storedKeySize) =>
        // Upgrade only: lowering the setting, by mistake or to shed CPU, never weakens a hash already stored.
        storedIterations < Iterations || storedKeySize != KeySize;

    private static byte[] Derive(string password, byte[] salt, int iterations, int keySize) => KeyDerivation.Pbkdf2(
        password: password,
        salt: salt,
        prf: KeyDerivationPrf.HMACSHA256,
        iterationCount: iterations,
        numBytesRequested: keySize);

    /// <summary>Reads <c>{iterations}.{salt}.{key}</c> without exceptions, so a bad row can't turn a sign-in into a 500.</summary>
    private static bool TryParse(string hashedPassword, out int iterations, out byte[] salt, out byte[] key)
    {
        string[] parts = hashedPassword.Split('.', 3);
        iterations = 0;
        salt = [];
        key = [];

        return parts.Length == 3
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out iterations)
            && iterations > 0
            && TryFromBase64(parts[1], out salt)
            && TryFromBase64(parts[2], out key)
            && key.Length > 0;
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
