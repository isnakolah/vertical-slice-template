using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct ApplicationUserOAuthRefreshTokenId;

public sealed record ApplicationUserOAuthRefreshToken : IAuditableEntity<ApplicationUserOAuthRefreshTokenId>
{
    private ApplicationUserOAuthRefreshToken()
    {
    }

    #region AuditTrail

    public ApplicationUserOAuthRefreshTokenId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public ApplicationUserId UserId { get; private init; }
    public ApplicationUser User { get; private init; } = null!;
    public OAuthProvider Provider { get; private init; } = OAuthProvider.Unknown;
    public string? Scope { get; private init; } = null;
    public string TokenHash { get; private init; } = "";
    public DateTime ExpiresAt { get; private init; }
    public DateTime? RevokedAt { get; private set; }
    
    public ApplicationUserOAuthRefreshTokenId? ReplacedByTokenId { get; private set; }
    public ApplicationUserOAuthRefreshToken? ReplacedByToken { get; private set; } 
    
    public static ApplicationUserOAuthRefreshToken Create(
        ApplicationUser user,
        OAuthProvider provider,
        string refreshTokenHash,
        DateTime expiresAt,
        string? scope = null
        )
    {
        return new ApplicationUserOAuthRefreshToken
        {
            User = user,
            UserId = user.Id,
            Provider = provider,
            TokenHash = refreshTokenHash,
            ExpiresAt = expiresAt,
            Scope = scope
        };
    }
    
    public void Revoke(DateTime dateRevoked) => RevokedAt = dateRevoked;
    
    public void Replace(ApplicationUserOAuthRefreshToken token)
    {
        ReplacedByToken = token;
    }
}
