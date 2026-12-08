namespace VerticalSlice.Api;

/// <summary>What checking a password against a stored hash found.</summary>
public enum PasswordVerification
{
    /// <summary>The password doesn't match, or the stored hash isn't one this hasher made.</summary>
    Failed,

    /// <summary>The password matches, and the hash is at the current cost.</summary>
    Succeeded,

    /// <summary>The password matches, but the hash was made at an older cost: store a new hash of the same password.</summary>
    SucceededRehashNeeded,
}

public interface IPasswordHasherService
{
    /// <summary>
    /// Generates a salted hash for the given plaintext password, at the configured cost.
    /// </summary>
    /// <param name="password">The plaintext password.</param>
    /// <returns>A formatted string containing iterations, salt, and hash.</returns>
    string HashPassword(string password);

    /// <summary>
    /// Verifies a plaintext password against a stored hash. Takes as long as a real check even when the stored hash
    /// is empty or malformed, so the response time doesn't say which accounts have a password.
    /// </summary>
    /// <param name="hashedPassword">The stored hash (iterations.salt.hash).</param>
    /// <param name="password">The plaintext password to verify.</param>
    PasswordVerification VerifyPassword(string hashedPassword, string password);

    /// <summary>
    /// Does the work of a verification at the current cost and discards it: for a sign-in whose email has no account,
    /// so it takes as long as one with the wrong password.
    /// </summary>
    void SimulateVerification(string password);
}
