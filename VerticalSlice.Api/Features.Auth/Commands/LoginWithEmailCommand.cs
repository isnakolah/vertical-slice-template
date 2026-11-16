using VerticalSlice.Api.Events;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

[AllowAnonymous]
[PasswordRateLimited]
[CreateCommand(
    route: Routes.Users.LoginWithEmail,
    summary: "Authenticates a user via email and password, returning auth and refresh tokens alongside user details.",
    description: "Processes a LoginRequestDTO and returns an AuthResponseDTO containing a JWT, refresh token (with expiry), and mapped user information."
)]
public sealed record LoginWithEmailCommand(
        [FromBody] LoginWithEmailPasswordRequestDTO LoginWithEmailPasswordRequestDto
    ) : IHttpRequest<LoginResponseDTO>;

public sealed class LoginWithEmailCommandHandler(
        ITokenGeneratorService tokenGeneratorService,
        IRefreshTokenService refreshTokenService,
        IPasswordHasherService passwordHasher,
        IApplicationDbContext dbContext,
        IMapper mapper,
        IPublisher publisher
    ): IHttpRequestHandler<LoginWithEmailCommand, LoginResponseDTO>
{
    public async Task<ApiResponse<LoginResponseDTO>> Handle(LoginWithEmailCommand request, CancellationToken cancellationToken)
    {
        // TODO: push event to load the user permission to cache(faster login)
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrDefaultAsync(user => user.Email == request.LoginWithEmailPasswordRequestDto.Email, cancellationToken);

        if (
            user == null 
            || !passwordHasher.VerifyPassword(user.PasswordHash, request.LoginWithEmailPasswordRequestDto.Password))
        {
            return ApiResult.Unauthorized<LoginResponseDTO>("Invalid email or password");
        }

        var (authToken, authTokenExpiresAt) = await tokenGeneratorService.GenerateUserToken(user.ID.Value, cancellationToken);

        var refreshToken = await refreshTokenService.GenerateRefreshTokenAsync(user.ID.Value, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        await publisher.Publish(new WarmApplicationUserFeaturesEvent(user), cancellationToken);

        return ApiResult.Ok(new LoginResponseDTO
        {
            AccessToken = authToken,
            AuthTokenExpiry = authTokenExpiresAt,
            RefreshToken = refreshToken.Token,
            RefreshTokenExpiry = refreshToken.ExpiresAt,
            User = mapper.Map<UserGetDTO>(user)
        });
    }
}

public sealed class LoginCommandValidator : AbstractValidator<LoginWithEmailCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(command => command.LoginWithEmailPasswordRequestDto)
            .SetValidator(new LoginRequestDTOValidator());
    }
}
