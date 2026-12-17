namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct ApplicationUserEmailTokenId;

/// <summary>What an emailed token proves: one purpose each, and a token for one is refused for the other.</summary>
public enum EmailTokenPurpose
{
    EmailConfirmation = 1,
    PasswordReset = 2,
}

/// <summary>
/// A single-use token sent in an email link: to confirm the address, or to reset the password. Only a hash of the
/// token is stored; the raw value exists only in the email.
/// </summary>
public sealed partial class ApplicationUserEmailToken : IAuditableEntity<ApplicationUserEmailTokenId>
{
    private ApplicationUserEmailToken()
    {
    }

    #region AuditTrail

    public ApplicationUserEmailTokenId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public ApplicationUserId UserId { get; private init; }
    public required ApplicationUser User { get; init; }
    public EmailTokenPurpose Purpose { get; private init; }
    public required string TokenHash { get; init; }
    public DateTime ExpiresAt { get; private init; }

    /// <summary>When it was redeemed, or set aside because a newer one was sent or the purpose was served another way.</summary>
    public DateTime? UsedAt { get; private set; }

    public static ApplicationUserEmailToken Create(
        ApplicationUser user,
        EmailTokenPurpose purpose,
        string tokenHash,
        DateTime expiresAt) => new()
    {
        User = user,
        UserId = user.Id,
        Purpose = purpose,
        TokenHash = tokenHash,
        ExpiresAt = expiresAt,
    };

    public bool IsRedeemable(DateTime now) => UsedAt == null && ExpiresAt > now;

    public void Use(DateTime now) => UsedAt ??= now;
}
