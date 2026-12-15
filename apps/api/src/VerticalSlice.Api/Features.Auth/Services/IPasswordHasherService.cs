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

/// <summary>Hashes passwords and checks them against stored hashes.</summary>
public interface IPasswordHasherService
{
    /// <summary>Returns a salted hash of a password, at the configured cost.</summary>
    /// <param name="password">The password to hash.</param>
    /// <returns>The iterations, salt and hash, as <c>iterations.salt.hash</c>.</returns>
    string HashPassword(string password);

    /// <summary>Checks a password against a stored hash.</summary>
    /// <param name="hashedPassword">The stored hash, from <see cref="HashPassword"/>.</param>
    /// <param name="password">The password to check.</param>
    /// <remarks>
    /// An empty or malformed hash takes as long as a real one, so the response time doesn't say which accounts have a password.
    /// </remarks>
    PasswordVerification VerifyPassword(string hashedPassword, string password);

    /// <summary>Takes as long as a real check, for a sign-in whose email has no account.</summary>
    /// <param name="password">The password that was sent.</param>
    void SimulateVerification(string password);
}
