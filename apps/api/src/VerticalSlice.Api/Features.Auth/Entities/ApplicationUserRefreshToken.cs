namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct ApplicationUserRefreshTokenId;

public sealed partial class ApplicationUserRefreshToken : IAuditableEntity<ApplicationUserRefreshTokenId>
{
    private ApplicationUserRefreshToken()
    {
    }

    #region AuditTrail

    public ApplicationUserRefreshTokenId Id { get; init; }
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
    public required string TokenHash { get; init; }
    public DateTime ExpiresAt { get; init; }
    public DateTime? RevokedAt { get; private set; }

    public ApplicationUserRefreshTokenId? ReplacedByTokenId { get; private set; }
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
            UserId = user.Id,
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