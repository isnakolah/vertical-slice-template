using System.Linq.Expressions;
using VerticalSlice.Api.Features.UserManagement.Events;

namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId]
public readonly partial record struct ApplicationUserId;

public sealed partial class ApplicationUser : IAuditableEntity<ApplicationUserId>, IVersioned, IHasDomainEvent
{
    private ApplicationUser()
    {
    }

    #region AuditTrail

    public ApplicationUserId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    /// <summary>Counts saves; the concurrency token, and the resource's ETag. Set by the database context.</summary>
    public long Version { get; init; }

    #endregion

    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}".Trim();
    public string Email { get; private set; } = string.Empty;

    /// <summary>
    /// <see cref="Email"/> as <see cref="NormalizeEmail"/> gives it: what sign-in and the taken-email checks compare,
    /// through its unique index. Comparing <c>Email.ToLower()</c> instead would wrap the column in a function, which
    /// no index can serve, so every sign-in would read the whole table.
    /// </summary>
    public string NormalizedEmail { get; private set; } = string.Empty;
    public bool IsEmailVerified { get; private set; }
    public string PhoneNumber { get; private set; } = string.Empty;
    public string ProfileImageUrl { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = null!;
    public bool IsActive { get; private set; }

    /// <summary>
    /// Whether they manage the whole system: roles, permissions and kill switches. No endpoint sets it; an operator does,
    /// with the <c>grant-system-admin</c> command. See <see cref="ICurrentUserAccess"/>.
    /// </summary>
    public bool IsSystemAdmin { get; private set; }

    public string? ProviderName { get; private set; }

    public ICollection<UserRole> Roles { get; init; } = [];
    public ICollection<ApplicationUserRefreshToken> RefreshTokens { get; init; } = [];
    public ICollection<ApplicationUserOAuthRefreshToken> OAuthRefreshTokens { get; init; } = [];

    public List<INotification> Events { get; init; } = [];

    public static ApplicationUser Create(
        string firstName,
        string lastName,
        string email,
        string phoneNumber,
        string passwordHash)
    {
        ApplicationUser user = new ApplicationUser
        {
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            NormalizedEmail = NormalizeEmail(email),
            PhoneNumber = phoneNumber,
            PasswordHash = passwordHash
        };

        user.Events.Add(new UserCreatedEvent(user));

        return user;
    }

    public static ApplicationUser CreateFromProvider(
        string firstName, 
        string lastName,
        string email, 
        string providerName)
    {
        ApplicationUser user = new ApplicationUser
        {
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            NormalizedEmail = NormalizeEmail(email),
            PhoneNumber = "",
            PasswordHash = "", // Provider users don't need password
            ProviderName = providerName,
            IsEmailVerified = true, // Assume provider emails are verified
            IsActive = true // Activate provider users by default
        };

        user.Events.Add(new UserCreatedEvent(user));

        return user;
    }

    public void Update(string firstName = "", string lastName = "", string email = "", string phoneNumber = "")
    {
        if (!string.IsNullOrWhiteSpace(firstName)) FirstName = firstName;

        if (!string.IsNullOrWhiteSpace(lastName)) LastName = lastName;

        if (!string.IsNullOrWhiteSpace(email))
        {
            Email = email;
            NormalizedEmail = NormalizeEmail(email);
        }

        if (!string.IsNullOrWhiteSpace(phoneNumber)) PhoneNumber = phoneNumber;
    }

    // public void SetRole(Role role) => Role = UserRole.Create(role, this);

    public void EmailVerified() => IsEmailVerified = true;

    /// <summary>
    /// The form every email is compared in: trimmed and lowercased the same way on every server, whatever its culture
    /// (<c>ToLower()</c> turns "I" into a dotless "ı" under Turkish). Compare it with <see cref="NormalizedEmail"/>.
    /// </summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    /// <summary>Returns a condition that holds for the account with an email address, in whatever case it's written.</summary>
    /// <param name="email">The address.</param>
    public static Expression<Func<ApplicationUser, bool>> WithEmail(string email)
    {
        string normalized = NormalizeEmail(email);

        return user => user.NormalizedEmail == normalized && !user.IsDeleted;
    }

    /// <summary>Returns a condition that holds for the account with an email address, if it isn't confirmed yet.</summary>
    /// <param name="email">The address.</param>
    public static Expression<Func<ApplicationUser, bool>> WithUnconfirmedEmail(string email)
    {
        string normalized = NormalizeEmail(email);

        return user => user.NormalizedEmail == normalized && !user.IsEmailVerified && !user.IsDeleted;
    }

    /// <summary>Replaces the stored hash, such as with one of the same password at a higher cost after a sign-in.</summary>
    public void ChangePasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public void Activate()
    {
        IsActive = true;
        Events.Add(new UserActivatedEvent(this));
    }

    public void Deactivate() => IsActive = false;

    public void GrantSystemAdmin() => IsSystemAdmin = true;

    public void RevokeSystemAdmin() => IsSystemAdmin = false;
}
