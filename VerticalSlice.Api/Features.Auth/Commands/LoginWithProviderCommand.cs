using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Auth.Services;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Features.Auth.Commands;

using LoginWithProviderOutcome = Outcome<
    LoginResponseDTO,
    AuthErrors.ProviderNotSupported,
    AuthErrors.ProviderRejected,
    AuthErrors.ProviderUnavailable,
    AuthErrors.ProviderProfileIncomplete,
    AuthErrors.AccountInactive,
    AuthErrors.TokenSigningFailed,
    AuthErrors.SessionNotSaved,
    RequestErrors.Invalid>;

[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(
    route: Routes.Auth.LoginWithProvider,
    summary: "Sign in with an external provider",
    description: "Exchanges the provider's authorization code for the user's profile, creates the account on a first sign-in, and returns an access token, a refresh token and the user."
)]
public sealed record LoginWithProviderCommand(
        [FromRoute] OAuthProvider Provider,
        [FromBody] LoginWithProviderRequestDTO Request
    ) : IValidatable
{
    // A route binds any number into an enum, so /login/99 reaches here.
    public void Validate(Rules rules) => rules.For(Provider, label: "OAuth provider").IsInEnum();
}

public sealed class LoginWithProviderCommandHandler(
        IOAuthProviderServiceFactory oAuthProviderServiceFactory,
        ILogger<LoginWithProviderCommandHandler> logger,
        IRefreshTokenService refreshTokenService,
        ITokenGeneratorService tokenGenerator,
        IApplicationDbContext context
    ) : IRequestHandler<LoginWithProviderCommand, LoginWithProviderOutcome>
{
    public async Task<LoginWithProviderOutcome> HandleAsync(LoginWithProviderCommand request, CancellationToken cancellationToken)
    {
        (IOAuthProviderService providerService, AuthErrors.ProviderNotSupported? error) = oAuthProviderServiceFactory
            .GetProviderService(request.Provider);

        if (error is AuthErrors.ProviderNotSupported)
            return error;

        (OAuthTokens providerTokens, OAuthProviderErrors? exchangeError) = await providerService.ExchangeCodeAsync(
            code: new OAuthCodeDTO
            {
                Code = request.Request.Code,
                RedirectUri = request.Request.RedirectUri,
                Scope = request.Request.Scope,
                CodeVerifier = request.Request.CodeVerifier
            },
            cancellationToken: cancellationToken);

        if (exchangeError != null)
            return exchangeError switch
            {
                AuthErrors.ProviderRejected rejected => rejected,
                AuthErrors.ProviderUnavailable unavailable => unavailable,
            };

        (OAuthUserInfo profile, OAuthProviderErrors? profileError) = await providerService.GetProfileAsync(
            accessToken: providerTokens.AccessToken,
            cancellationToken: cancellationToken);

        if (profileError != null)
            return profileError switch
            {
                AuthErrors.ProviderRejected rejected => rejected,
                AuthErrors.ProviderUnavailable unavailable => unavailable,
            };

        if (profile.Email is not string email || string.IsNullOrWhiteSpace(email))
        {
            logger.LogWarning("{Provider}'s profile has no email address", request.Provider);

            return new AuthErrors.ProviderProfileIncomplete(request.Provider);
        }

        (ApplicationUser user, Errors<AuthErrors.AccountInactive, AuthErrors.ProviderProfileIncomplete>? accountError) =
            await FindOrCreateAccountAsync(email: email, profile: profile, provider: request.Provider, cancellationToken: cancellationToken);

        if (accountError != null)
            return accountError switch
            {
                AuthErrors.AccountInactive inactive => inactive,
                AuthErrors.ProviderProfileIncomplete incomplete => incomplete,
            };

        // Saved with the account, when it's new, so a sign-in stores all of its session or none of it.
        IssuedRefreshToken refreshToken = refreshTokenService.IssueRefreshToken(user);

        SaveErrors? saveError = await context.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                // Another sign-in with the same email created the account first. Trying again signs in to it.
                PersistenceErrors.Duplicate => new AuthErrors.SessionNotSaved(Cause: null),
                PersistenceErrors.ReferenceMissing => new AuthErrors.SessionNotSaved(Cause: null),
                PersistenceErrors.Changed => new AuthErrors.SessionNotSaved(Cause: null),
                PersistenceErrors.SaveFailed saveFailed => new AuthErrors.SessionNotSaved(saveFailed.Cause),
            };

        // After the save, because a new account's ID is assigned by it.
        (IssuedAccessToken accessToken, AuthErrors.TokenSigningFailed? signError) = await tokenGenerator.GenerateUserTokenAsync(
            user: user,
            provider: request.Provider,
            providerAccessToken: providerTokens.AccessToken,
            cancellationToken: cancellationToken);

        if (signError is AuthErrors.TokenSigningFailed)
            return signError;

        return new LoginResponseDTO
        {
            AccessToken = accessToken.Token,
            AuthTokenExpiry = accessToken.ExpiresAt,
            RefreshToken = refreshToken.Token,
            RefreshTokenExpiry = refreshToken.ExpiresAt,
            User = user.ToUserViewModel()
        };
    }

    /// <summary>
    /// The account the provider's email belongs to, or a new one (added, not saved) on a first sign-in. Deleted
    /// accounts are found too: the email is still theirs (it's unique), so a new account can't take it.
    /// </summary>
    private async Task<Outcome<ApplicationUser, AuthErrors.AccountInactive, AuthErrors.ProviderProfileIncomplete>> FindOrCreateAccountAsync(
        string email, OAuthUserInfo profile, OAuthProvider provider, CancellationToken cancellationToken)
    {
        (ApplicationUser existing, AuthErrors.AccountNotFound? lookupError) = await context
            .GetQueryable<ApplicationUser>()
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Include(account => account.Roles)
                .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                predicate: account => account.Email == email,
                onMissing: () => new AuthErrors.AccountNotFound(email),
                cancellationToken: cancellationToken);

        if (lookupError is AuthErrors.AccountNotFound)
            return CreateAccount(email: email, profile: profile, provider: provider);

        if (existing.IsDeleted || !existing.IsActive)
            return new AuthErrors.AccountInactive();

        return existing;
    }

    private Outcome<ApplicationUser, AuthErrors.AccountInactive, AuthErrors.ProviderProfileIncomplete> CreateAccount(string email, OAuthUserInfo profile, OAuthProvider provider)
    {
        if (string.IsNullOrWhiteSpace(profile.FirstName) || string.IsNullOrWhiteSpace(profile.LastName))
        {
            logger.LogWarning("{Provider}'s profile has no first or last name for a new account", provider);

            return new AuthErrors.ProviderProfileIncomplete(provider);
        }

        ApplicationUser created = ApplicationUser.CreateFromProvider(
            firstName: profile.FirstName,
            lastName: profile.LastName,
            email: email,
            providerName: provider.ToString());

        context.Add(created);

        return created;
    }
}
