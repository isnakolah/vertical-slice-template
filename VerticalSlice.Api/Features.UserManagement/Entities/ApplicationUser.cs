using VerticalSlice.Api.Features.UserManagement.Events;

namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId]
public readonly partial record struct ApplicationUserID;

public sealed record ApplicationUser : IAuditableEntity<ApplicationUserID>, IHasDomainEvent
{
    private ApplicationUser()
    {
    }

    #region AuditTrail

    public ApplicationUserID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}".Trim();
    public string Email { get; private set; } = string.Empty;
    public bool IsEmailVerified { get; private set; }
    public string PhoneNumber { get; private set; } = string.Empty;
    public string ProfileImageUrl { get; private set; } = string.Empty;
    public string PasswordHash { get; init; } = null!;
    public bool IsActive { get; private set; }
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
        var user = new ApplicationUser
        {
            FirstName = firstName,
            LastName = lastName,
            Email = email,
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
        var user = new ApplicationUser
        {
            FirstName = firstName,
            LastName = lastName,
            Email = email,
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

        if (!string.IsNullOrWhiteSpace(email)) Email = email;

        if (!string.IsNullOrWhiteSpace(phoneNumber)) PhoneNumber = phoneNumber;
    }

    // public void SetRole(Role role) => Role = UserRole.Create(role, this);

    public void EmailVerified() => IsEmailVerified = true;

    public void Activate()
    {
        IsActive = true;
        Events.Add(new UserActivatedEvent(this));
    }

    public void Deactivate() => IsActive = false;
}
