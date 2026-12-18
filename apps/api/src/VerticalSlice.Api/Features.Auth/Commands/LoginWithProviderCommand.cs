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

/// <summary>Sign in with an external provider</summary>
/// <remarks>
/// Exchanges the provider's authorization code for the user's profile, creates the account on a first sign-in, and returns
/// an access token, a refresh token and the user. The answer is <see cref="AuthErrors.ProviderNotSupported"/> when this API
/// isn't configured for the provider, <see cref="AuthErrors.ProviderRejected"/> when the provider refuses the code, and
/// <see cref="AuthErrors.ProviderUnavailable"/> when the provider can't be reached.
/// </remarks>
/// <param name="Provider">The provider to sign in with.</param>
[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(Routes.Auth.LoginWithProvider)]
public sealed record LoginWithProviderCommand(
        [FromRoute] OAuthProvider Provider,
        [FromBody] LoginWithProviderRequestDTO Request
    ) : IValidatable, INotReplayableRequest, IControlPlaneRequest, IHasRequestPromises<LoginWithProviderCommand>
{
    public static void Promises(RequestPromises<LoginWithProviderCommand> it) => it
        .IsSentBy(Audience.Anyone)
        .RefusesUnknownInput<AuthErrors.ProviderNotSupported, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>();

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

        if (exchangeError is { } exchangeFailed)
            return exchangeFailed.PassOn<LoginWithProviderOutcome>();

        (OAuthUserInfo profile, OAuthProviderErrors? profileError) = await providerService.GetProfileAsync(
            accessToken: providerTokens.AccessToken,
            cancellationToken: cancellationToken);

        if (profileError is { } profileFailed)
            return profileFailed.PassOn<LoginWithProviderOutcome>();

        if (profile.Email is not string email || string.IsNullOrWhiteSpace(email))
        {
            logger.LogWarning("{Provider}'s profile has no email address", request.Provider);

            return new AuthErrors.ProviderProfileIncomplete(request.Provider);
        }

        (ApplicationUser user, Errors<AuthErrors.AccountInactive, AuthErrors.ProviderProfileIncomplete>? accountError) =
            await FindOrCreateAccountAsync(email: email, profile: profile, provider: request.Provider, cancellationToken: cancellationToken);

        if (accountError is { } accountFailed)
            return accountFailed.PassOn<LoginWithProviderOutcome>();

        // Saved with the account, when it's new, so a sign-in stores all of its session or none of it.
        IssuedRefreshToken refreshToken = refreshTokenService.IssueRefreshToken(user);

        SaveErrors? saveError = await context.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                // Another sign-in with the same email created the account first. Trying again signs in to it.
                .Replace((PersistenceErrors.Duplicate duplicate) => new AuthErrors.SessionNotSaved(Cause: null))
                .Replace((PersistenceErrors.ReferenceMissing referenceMissing) => new AuthErrors.SessionNotSaved(Cause: null))
                .Replace((PersistenceErrors.Changed changed) => new AuthErrors.SessionNotSaved(Cause: null))
                .Replace((PersistenceErrors.SaveFailed saveFailed) => new AuthErrors.SessionNotSaved(saveFailed.Cause))
                .PassOn<LoginWithProviderOutcome>();

        // After the save, because a new account's ID is assigned by it.
        (IssuedAccessToken accessToken, AuthErrors.TokenSigningFailed? signError) = await tokenGenerator.GenerateUserTokenAsync(
            user: user,
            provider: request.Provider,
            providerAccessToken: providerTokens.AccessToken,
            cancellationToken: cancellationToken);

        if (signError is AuthErrors.TokenSigningFailed)
            return signError;

        return LoginResponseDTO.For(user, accessToken, refreshToken);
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
