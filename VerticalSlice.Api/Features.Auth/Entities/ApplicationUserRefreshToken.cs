namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct ApplicationUserRefreshTokenID;

public sealed record ApplicationUserRefreshToken : IAuditableEntity<ApplicationUserRefreshTokenID>
{
    private ApplicationUserRefreshToken()
    {
    }

    #region AuditTrail

    public ApplicationUserRefreshTokenID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion
    
    public ApplicationUserID UserId { get; private init; }
    public required ApplicationUser User { get; init; }
    public required string TokenHash { get; init; }
    public DateTime ExpiresAt { get; init; }
    public DateTime? RevokedAt { get; private set; }

    public ApplicationUserRefreshTokenID? ReplacedByTokenId { get; private set; }
    public ApplicationUserRefreshToken? ReplacedByToken { get; private set; } 

    public static ApplicationUserRefreshToken Create(
        ApplicationUser user, 
        string tokenHash,
        DateTime expiresAt
        )
    {
        return new ApplicationUserRefreshToken
        {
            User = user,
            UserId = user.ID,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt
        };
    }
    
    public void Revoke(DateTime dateRevoked) => RevokedAt = dateRevoked;
    
    public void Replace(ApplicationUserRefreshToken token)
    {
        ReplacedByToken = token;
    }
}