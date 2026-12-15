using System.Security.Cryptography;
using System.Text;
using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api;

/// <inheritdoc/>
public sealed class RefreshTokenService(
        IApplicationDbContext dbContext,
        IDateTimeService dateTimeService,
        IOptions<RefreshTokenSettings> refreshTokenSettings
    ) : IRefreshTokenService
{
    /// <inheritdoc />
    public IssuedRefreshToken IssueRefreshToken(ApplicationUser user)
    {
        (ApplicationUserRefreshToken _, IssuedRefreshToken issued) = Issue(user);

        return issued;
    }

    /// <inheritdoc />
    public async Task<Outcome<RotatedRefreshToken, AuthErrors.RefreshTokenInvalid, AuthErrors.RefreshTokenReused>> RotateRefreshTokenAsync(
        string token, CancellationToken cancellationToken)
    {
        string hash = ComputeSha256Hash(rawData: token);

        (ApplicationUserRefreshToken existing, AuthErrors.RefreshTokenInvalid? error) = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .Include(refreshToken => refreshToken.User)
                .ThenInclude(user => user.Roles)
                    .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                // The hash is unique, and the token is random: having it is the proof of whose session this is.
                predicate: refreshToken => refreshToken.TokenHash == hash && !refreshToken.User.IsDeleted,
                onMissing: () => new AuthErrors.RefreshTokenInvalid(),
                cancellationToken: cancellationToken);

        if (error is AuthErrors.RefreshTokenInvalid)
            return error;

        if (existing.ExpiresAt <= dateTimeService.UtcNow)
            return new AuthErrors.RefreshTokenInvalid();

        // Rotated already, so this is the second time it's been sent: by the client and by someone with a copy, in
        // either order. Ending the whole session locks out whichever of them is the thief.
        if (existing.ReplacedByTokenId != null)
        {
            await RevokeIssuedFromAsync(existing, cancellationToken);
            return new AuthErrors.RefreshTokenReused();
        }

        if (existing.RevokedAt != null || !existing.User.IsActive)
            return new AuthErrors.RefreshTokenInvalid();

        existing.Revoke(dateRevoked: dateTimeService.UtcNow);

        (ApplicationUserRefreshToken replacement, IssuedRefreshToken issued) = Issue(existing.User);

        existing.Replace(replacement);

        return new RotatedRefreshToken(existing.User, issued);
    }

    /// <summary>
    /// Revokes every token rotated from <paramref name="reused"/>, following each one's replacement. Tokens from the
    /// user's other sign-ins aren't in the chain, so those sessions keep working.
    /// </summary>
    private async Task RevokeIssuedFromAsync(ApplicationUserRefreshToken reused, CancellationToken cancellationToken)
    {
        // Every token of the chain was issued after this one; one query, then the chain is followed in memory.
        Dictionary<ApplicationUserRefreshTokenId, ApplicationUserRefreshToken> issuedSince = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .Where(refreshToken => refreshToken.UserId == reused.UserId && refreshToken.CreatedOn >= reused.CreatedOn)
            .ToDictionaryAsync(refreshToken => refreshToken.Id, cancellationToken);

        DateTime now = dateTimeService.UtcNow;

        for (ApplicationUserRefreshTokenId? next = reused.ReplacedByTokenId;
             next is { } id && issuedSince.TryGetValue(id, out ApplicationUserRefreshToken? replacement);
             next = replacement.ReplacedByTokenId)
        {
            if (replacement.RevokedAt == null)
                replacement.Revoke(dateRevoked: now);
        }
    }

    private (ApplicationUserRefreshToken Stored, IssuedRefreshToken Issued) Issue(ApplicationUser user)
    {
        // Only the hash is stored, so the raw token has to reach the client now or it's lost.
        string rawToken = GenerateRawToken();

        ApplicationUserRefreshToken refreshToken = ApplicationUserRefreshToken.Create(
            user: user,
            tokenHash: ComputeSha256Hash(rawToken),
            expiresAt: dateTimeService.UtcNow.AddDays(refreshTokenSettings.Value.ExpiryDays));

        dbContext.Add(refreshToken);

        return (refreshToken, new IssuedRefreshToken(rawToken, refreshToken.ExpiresAt));
    }

    /// <summary>Computes the SHA-256 hash of a token, as Base64.</summary>
    /// <param name="rawData">The raw token.</param>
    public static string ComputeSha256Hash(string rawData)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));

        return Convert.ToBase64String(bytes);
    }

    private static string GenerateRawToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
}
