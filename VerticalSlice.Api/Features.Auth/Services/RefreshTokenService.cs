using System.Security.Cryptography;
using System.Text;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace VerticalSlice.Api;

public sealed class RefreshTokenService(
    IApplicationDbContext dbContext,
    IDateTimeService dateTimeService,
    IOptions<RefreshTokenSettings> refreshTokenSettings
) : IRefreshTokenService
{ 
    public async Task<IssuedRefreshToken> GenerateRefreshTokenAsync(int userId, CancellationToken cancellationToken)
    {
        var (_, issuedToken) = await IssueAsync(userId, cancellationToken);

        return issuedToken;
    }

    public async Task<IssuedRefreshToken> RotateRefreshTokenAsync(string token, int userId, CancellationToken cancellationToken)
    {
        var hash = ComputeSha256Hash(rawData: token);

        var existing = await dbContext.GetQueryable<ApplicationUserRefreshToken>()
            .Where(appRefreshToken => 
                appRefreshToken.UserId == userId 
                && appRefreshToken.TokenHash == hash)
            .Include(appUserRefreshToken => appUserRefreshToken.User)
            .FirstOrDefaultAsync(cancellationToken: cancellationToken);

        if (existing == null || existing.ExpiresAt <= DateTime.UtcNow || existing.RevokedAt != null)
        {
            throw new SecurityTokenException(message: "Invalid or expired refresh token");
        }

        existing.Revoke(dateRevoked: dateTimeService.UtcNow);

        var (newToken, issuedToken) = await IssueAsync(existing.UserId, cancellationToken);

        existing.Replace(newToken);

        await dbContext.SaveChangesAsync(cancellationToken: cancellationToken);

        return issuedToken;
    }

    public async Task RevokeRefreshTokenAsync(string token, int userId, CancellationToken cancellationToken)
    {
        var hash = ComputeSha256Hash(token);

        var existing = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .Where(rt => rt.UserId == userId && rt.TokenHash == hash)
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            existing.Revoke(dateTimeService.UtcNow);
                
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<(ApplicationUserRefreshToken Stored, IssuedRefreshToken Issued)> IssueAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.Id == userId, cancellationToken);

        // Only the hash is stored, so the raw token has to reach the client now or it's lost.
        var rawToken = GenerateRawToken();

        var refreshToken = ApplicationUserRefreshToken.Create(
            user: user,
            tokenHash: ComputeSha256Hash(rawToken),
            expiresAt: dateTimeService.UtcNow.AddDays(refreshTokenSettings.Value.ExpiryDays));

        dbContext.Add(refreshToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        return (refreshToken, new IssuedRefreshToken(rawToken, refreshToken.ExpiresAt));
    }

    public static string ComputeSha256Hash(string rawData)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));

        return Convert.ToBase64String(bytes);
    }

    private static string GenerateRawToken()
    {
        var randomBytes = new byte[64];

        using var rng = RandomNumberGenerator.Create();

        rng.GetBytes(randomBytes);

        var rawToken = Convert.ToBase64String(randomBytes);

        return rawToken;
    }
}