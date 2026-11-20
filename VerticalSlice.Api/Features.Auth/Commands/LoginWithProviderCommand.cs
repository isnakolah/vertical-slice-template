using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Auth.Services;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

[AllowAnonymous]
[PasswordRateLimited]
[CreateCommand(
    route: Routes.Users.LoginWithProvider,
    summary: "Authenticate a user via an external provider",
    description: "Accepts an OAuthProvider as a route parameter, initiates the external provider login flow, and returns a LoginResponseDTO with authentication tokens on success."
)]
public sealed record LoginWithProviderCommand(
        [FromRoute] OAuthProvider Provider,
        [FromBody] LoginWithProviderRequestDto Request
    ) : IHttpRequest<LoginResponseDto>;

public sealed class LoginWithProviderCommandHandler(
        IoAuthProviderServiceFactory oAuthProviderServiceFactory,
        ILogger<LoginWithProviderCommandHandler> logger,
        IRefreshTokenService refreshTokenService,
        ITokenGeneratorService tokenGenerator,
        IApplicationDbContext context,
        IMapper mapper
    ) : IHttpRequestHandler<LoginWithProviderCommand, LoginResponseDto>
{
    public async Task<ApiResponse<LoginResponseDto>> Handle(LoginWithProviderCommand request, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Provider))
        {
            logger.LogWarning("Invalid OAuth provider specified: {Provider}", request.Provider);

            return ApiResult.BadRequest<LoginResponseDto>("Invalid OAuth provider.");
        }

        if (string.IsNullOrWhiteSpace(request.Request.Code) || string.IsNullOrWhiteSpace(request.Request.RedirectUri))
        {
            return ApiResult.BadRequest<LoginResponseDto>("Authorization code and redirect URI are required.");
        }

        try
        {
            var oAuthProviderService = oAuthProviderServiceFactory.GetProviderService(request.Provider);

            var providerAccessTokenResult = await oAuthProviderService
                .ExchangeCodeAsync(new OAuthCodeDto
                {
                    Code = request.Request.Code,
                    RedirectUri = request.Request.RedirectUri,
                    Scope = request.Request.Scope,
                    CodeVerifier = request.Request.CodeVerifier
                });

            if (!providerAccessTokenResult.Success)
            {
                logger.LogWarning("Token exchange failed for provider {Provider}: {Error}", request.Provider, providerAccessTokenResult.Error);
                return ApiResult.Unauthorized<LoginResponseDto>("Failed to authenticate with the external provider.");
            }

            var providerProfileResult = await oAuthProviderService.GetProfileAsync(providerAccessTokenResult.ProviderAccessToken!);

            if (!providerAccessTokenResult.Success || !providerProfileResult.Success)
            {
                logger.LogWarning("Failed to retrieve user profile from provider {Provider}: {Error}", request.Provider, providerProfileResult.Error);
                return ApiResult.Unauthorized<LoginResponseDto>("Failed to retrieve user information from the external provider.");
            }
            
            var user = await context
                .GetQueryable<ApplicationUser>()
                .FirstOrDefaultAsync(
                    user => 
                        user.Email == providerProfileResult.Email 
                        && !user.IsDeleted, 
                    cancellationToken);

            if (user is not null && !user.IsActive)
            {
                return ApiResult.Unauthorized<LoginResponseDto>("Invalid provider or user information");
            }

            try
            {
                if (string.IsNullOrWhiteSpace(providerProfileResult.Email) 
                    || string.IsNullOrWhiteSpace(providerProfileResult.FirstName) 
                    || string.IsNullOrWhiteSpace(providerProfileResult.LastName))
                {
                    logger.LogWarning("Provider profile did not return valid user information. Email: {Email}, FirstName: {FirstName}, LastName: {LastName} Provider: {Provider}", providerProfileResult.Email, providerProfileResult.FirstName, providerProfileResult.LastName, request.Provider);

                    return ApiResult.BadRequest<LoginResponseDto>("Provider profile did not return a valid email address.");
                }
                user = ApplicationUser.CreateFromProvider(
                    firstName: providerProfileResult.FirstName ?? string.Empty,
                    lastName: providerProfileResult.LastName ?? string.Empty,
                    email: providerProfileResult.Email ?? string.Empty,
                    providerName: request.Provider.ToString()
                );

                context.Add(user);
                
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to create new user from OAuth profile. Email: {Email}, Provider: {Provider}", providerProfileResult.Email, request.Provider);
                return ApiResult.BadRequest<LoginResponseDto>("Failed to create or retrieve user account.");
            }

            var (authToken, authTokenExpiresAt) = await tokenGenerator
                .GenerateUserToken(
                    user.Id,
                    request.Provider,
                    providerAccessTokenResult.ProviderAccessToken,
                    cancellationToken
                );

            var refreshToken = await refreshTokenService.GenerateRefreshTokenAsync(user.Id.Value, cancellationToken);

            await context.SaveChangesAsync(cancellationToken);

            return ApiResult.Ok(new LoginResponseDto
            {
                AccessToken = authToken,
                AuthTokenExpiry = authTokenExpiresAt,
                RefreshToken = refreshToken.Token,
                RefreshTokenExpiry = refreshToken.ExpiresAt,
                User = mapper.Map<UserGetDto>(user)
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during OAuth authentication with provider {Provider}", request.Provider);

            return ApiResult.BadRequest<LoginResponseDto>("An unexpected error occurred during authentication.");
        }
    }
}

public sealed class LoginWithProviderCommandValidator : AbstractValidator<LoginWithProviderCommand>
{
    public LoginWithProviderCommandValidator()
    {
        RuleFor(command => command.Provider)
            .IsInEnum().WithMessage("Invalid OAuth provider specified");

        RuleFor(command => command.Request)
            .SetValidator(new LoginWithProviderRequestDtoValidator());
    }
}
