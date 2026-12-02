using System.Security.Cryptography;
using System.Text;
using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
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
    public async Task<Outcome<RotatedRefreshToken, AuthErrors.RefreshTokenInvalid>> RotateRefreshTokenAsync(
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

        if (existing.ExpiresAt <= dateTimeService.UtcNow || existing.RevokedAt != null || !existing.User.IsActive)
            return new AuthErrors.RefreshTokenInvalid();

        existing.Revoke(dateRevoked: dateTimeService.UtcNow);

        (ApplicationUserRefreshToken replacement, IssuedRefreshToken issued) = Issue(existing.User);

        existing.Replace(replacement);

        return new RotatedRefreshToken(existing.User, issued);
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
