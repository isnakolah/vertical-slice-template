namespace VerticalSlice.Api;

public interface IPasswordHasherService
{
    /// <summary>
    /// Generates a salted hash for the given plaintext password.
    /// </summary>
    /// <param name="password">The plaintext password.</param>
    /// <returns>A formatted string containing iterations, salt, and hash.</returns>
    string HashPassword(string password);

    /// <summary>
    /// Verifies a plaintext password against a stored hash.
    /// </summary>
    /// <param name="hashedPassword">The stored hash (iterations.salt.hash).</param>
    /// <param name="password">The plaintext password to verify.</param>
    /// <returns>True if the password matches the hash; otherwise false.</returns>
    bool VerifyPassword(string hashedPassword, string password);
}