using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

[Authorize]
[PasswordRateLimited]
[CreateCommand(
    route: Routes.Users.Logout,
    summary: "Log out the current user",
    description: "Revokes all of the current user's refresh tokens. Access tokens already issued keep working until they expire."
)]
public sealed record LogoutCurrentUserCommand
    : IHttpRequest;

public sealed class LogoutCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService,
        IDateTimeService dateTimeService,
        ILogger<LogoutCommandHandler> logger
    ) : IHttpRequestHandler<LogoutCurrentUserCommand>
{
    public async Task<IResult> HandleAsync(LogoutCurrentUserCommand request, CancellationToken cancellationToken)
    {
        // TODO: logout provider tokens if applicable (e.g., OAuth)
        var activeRefreshTokens = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .Where(appRefreshToken =>
                appRefreshToken.UserId == currentUserService.UserId
                && appRefreshToken.RevokedAt == null
                && appRefreshToken.ExpiresAt > dateTimeService.UtcNow)
            .ToArrayAsync(cancellationToken);

        if (activeRefreshTokens.Length == 0)
        {
            return ApiResult.BadRequest("No active session found for the current user.");
        }

        foreach (var refreshToken in activeRefreshTokens)
        {
            refreshToken.Revoke(dateTimeService.UtcNow);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        
        logger.LogInformation("User {UserId} logged out successfully at {Time}", currentUserService.UserId, dateTimeService.UtcNow);
        
        return ApiResult.Ok();
    }
}
