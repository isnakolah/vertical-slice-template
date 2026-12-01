using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// The one place a provider's HTTP API is called. It sends the request, reads the JSON answer, and returns each way
/// that can fail as an error:
/// <list type="bullet">
/// <item>a 400, 401 or 403 is the provider refusing what was sent: <see cref="AuthErrors.ProviderRejected"/>;</item>
/// <item>no connection, a timeout, any other failing status (a 5xx, a 429) or a body that isn't the expected JSON is
/// the provider being unavailable: <see cref="AuthErrors.ProviderUnavailable"/>, with the exception as its cause.</item>
/// </list>
/// Neither carries the provider's response text. Nothing here logs a URL or a body, because either may hold a token.
/// </summary>
internal static class OAuthHttpAdapter
{
    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    extension(HttpClient client)
    {
        [ErrorAdapter]
        public async Task<Outcome<T, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> SendToProviderAsync<T>(
            HttpRequestMessage request,
            OAuthProvider provider,
            ILogger logger,
            CancellationToken cancellationToken)
            where T : class
        {
            HttpResponseMessage response;

            try
            {
                response = await client.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                return Unavailable(provider, logger, exception);
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                // HttpClient.Timeout ran out. The caller's own cancellation isn't caught: it ends the request.
                return Unavailable(provider, logger, exception);
            }

            using (response)
            {
                if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    logger.LogWarning("{Provider} refused the request with status {StatusCode}", provider, (int)response.StatusCode);

                    return new AuthErrors.ProviderRejected(provider);
                }

                if (!response.IsSuccessStatusCode)
                    return Unavailable(provider, logger, new HttpRequestException(
                        message: $"{provider} answered with status {(int)response.StatusCode}.",
                        inner: null,
                        statusCode: response.StatusCode));

                T? body;

                try
                {
                    body = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
                }
                catch (JsonException exception)
                {
                    return Unavailable(provider, logger, exception);
                }
                catch (NotSupportedException exception)
                {
                    // A charset the JSON reader can't decode.
                    return Unavailable(provider, logger, exception);
                }
                catch (HttpRequestException exception)
                {
                    // The connection dropped while the body was read.
                    return Unavailable(provider, logger, exception);
                }

                if (body is null)
                    return Unavailable(provider, logger, new JsonException($"{provider} answered with an empty body."));

                return body;
            }
        }
    }

    /// <summary>
    /// The provider's client ID or secret is missing. The factory checks this before handing out a service, so this
    /// means the configuration changed since; it's the server's fault, not the client's.
    /// </summary>
    public static AuthErrors.ProviderUnavailable NotConfigured(OAuthProvider provider, ILogger logger)
    {
        logger.LogError("{Provider} has no client ID and secret configured", provider);

        return new AuthErrors.ProviderUnavailable(provider, Cause: null);
    }

    /// <summary>An answer that was read but lacks what the app needs, such as a profile without an ID.</summary>
    public static AuthErrors.ProviderUnavailable Malformed(OAuthProvider provider, ILogger logger, string problem) =>
        Unavailable(provider, logger, new JsonException(problem));

    private static AuthErrors.ProviderUnavailable Unavailable(OAuthProvider provider, ILogger logger, Exception exception)
    {
        logger.LogError(exception, "{Provider} couldn't be used", provider);
        Activity.Current?.AddException(exception);

        return new AuthErrors.ProviderUnavailable(provider, exception);
    }
}

/// <summary>Token requests, which every provider answers in the OAuth 2.0 shape (RFC 6749, section 5.1).</summary>
internal static class OAuthTokenRequests
{
    // Most providers don't say how long a token lasts unless asked; an hour is the common default.
    private const int DefaultExpirySeconds = 3600;

    extension(HttpClient client)
    {
        /// <summary>
        /// Sends a token request and reads the tokens. An answer without an access token is the provider answering in a
        /// shape the app can't use: <see cref="AuthErrors.ProviderUnavailable"/>.
        /// </summary>
        /// <param name="refreshTokenIfNoneIssued">The refresh token to keep when the provider doesn't issue a new one, such as on a refresh.</param>
        public async Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> RequestTokensAsync(
            HttpRequestMessage request,
            OAuthProvider provider,
            ILogger logger,
            string? refreshTokenIfNoneIssued,
            CancellationToken cancellationToken)
        {
            (OAuthTokenResponse response, OAuthProviderErrors? error) = await client.SendToProviderAsync<OAuthTokenResponse>(
                request: request,
                provider: provider,
                logger: logger,
                cancellationToken: cancellationToken);

            if (error != null)
                return error switch
                {
                    AuthErrors.ProviderRejected rejected => rejected,
                    AuthErrors.ProviderUnavailable unavailable => unavailable,
                };

            if (string.IsNullOrEmpty(response.AccessToken))
                return OAuthHttpAdapter.Malformed(provider, logger, $"{provider}'s token response has no access_token.");

            return new OAuthTokens(
                AccessToken: response.AccessToken,
                RefreshToken: response.RefreshToken ?? refreshTokenIfNoneIssued,
                AccessTokenExpiresAt: DateTime.UtcNow.AddSeconds(response.ExpiresIn ?? DefaultExpirySeconds),
                Scope: response.Scope);
        }
    }
}

/// <summary>A token endpoint's answer. Providers use the OAuth names, in snake_case.</summary>
internal sealed record OAuthTokenResponse(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("token_type")] string? TokenType,
    [property: JsonPropertyName("expires_in")] int? ExpiresIn,
    [property: JsonPropertyName("refresh_token")] string? RefreshToken,
    [property: JsonPropertyName("scope")] string? Scope);
