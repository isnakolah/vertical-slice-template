using System.Security.Cryptography;
using System.Text;
using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api;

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
    public async Task<Outcome<IssuedRefreshToken, AuthErrors.RefreshTokenInvalid>> RotateRefreshTokenAsync(
        string token, ApplicationUser user, CancellationToken cancellationToken)
    {
        string hash = ComputeSha256Hash(rawData: token);

        (ApplicationUserRefreshToken existing, AuthErrors.RefreshTokenInvalid? error) = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .FirstOrErrorAsync(
                predicate: refreshToken => refreshToken.UserId == user.Id && refreshToken.TokenHash == hash,
                onMissing: () => new AuthErrors.RefreshTokenInvalid(),
                cancellationToken: cancellationToken);

        if (error is AuthErrors.RefreshTokenInvalid)
            return error;

        if (existing.ExpiresAt <= dateTimeService.UtcNow || existing.RevokedAt != null)
            return new AuthErrors.RefreshTokenInvalid();

        existing.Revoke(dateRevoked: dateTimeService.UtcNow);

        (ApplicationUserRefreshToken replacement, IssuedRefreshToken issued) = Issue(user);

        existing.Replace(replacement);

        return issued;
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

    public static string ComputeSha256Hash(string rawData)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));

        return Convert.ToBase64String(bytes);
    }

    private static string GenerateRawToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
}
