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
        [FromBody] LoginWithEmailPasswordRequestDto LoginWithEmailPasswordRequestDto
    ) : IHttpRequest<LoginResponseDto>;

public sealed class LoginWithEmailCommandHandler(
        ITokenGeneratorService tokenGeneratorService,
        IRefreshTokenService refreshTokenService,
        IPasswordHasherService passwordHasher,
        IApplicationDbContext dbContext,
        IMapper mapper,
        IEventPublisher publisher
    ): IHttpRequestHandler<LoginWithEmailCommand, LoginResponseDto>
{
    public async Task<ApiResponse<LoginResponseDto>> Handle(LoginWithEmailCommand request, CancellationToken cancellationToken)
    {
        // TODO: push event to load the user permission to cache(faster login)
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrDefaultAsync(user => user.Email == request.LoginWithEmailPasswordRequestDto.Email, cancellationToken);

        if (
            user == null 
            || !passwordHasher.VerifyPassword(user.PasswordHash, request.LoginWithEmailPasswordRequestDto.Password))
        {
            return ApiResult.Unauthorized<LoginResponseDto>("Invalid email or password");
        }

        var (authToken, authTokenExpiresAt) = await tokenGeneratorService.GenerateUserToken(user.Id.Value, cancellationToken);

        var refreshToken = await refreshTokenService.GenerateRefreshTokenAsync(user.Id.Value, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        await publisher.Publish(new WarmApplicationUserFeaturesEvent(user), cancellationToken);

        return ApiResult.Ok(new LoginResponseDto
        {
            AccessToken = authToken,
            AuthTokenExpiry = authTokenExpiresAt,
            RefreshToken = refreshToken.Token,
            RefreshTokenExpiry = refreshToken.ExpiresAt,
            User = mapper.Map<UserGetDto>(user)
        });
    }
}

public sealed class LoginCommandValidator : AbstractValidator<LoginWithEmailCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(command => command.LoginWithEmailPasswordRequestDto)
            .SetValidator(new LoginRequestDtoValidator());
    }
}
