using System.Net;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary>Stands in for a provider's HTTP API: answers each request with what the test says.</summary>
internal sealed class StubProviderHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    /// <summary>Each request's body, read when it was sent: the caller disposes the request afterwards.</summary>
    public List<string?> Bodies { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        Bodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));

        return answer(request);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

/// <summary>Named HTTP clients, one per provider, as the app registers them, for building provider services in a test.</summary>
internal sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public List<string> Names { get; } = [];

    public HttpClient CreateClient(string name)
    {
        Names.Add(name);

        return new HttpClient(handler, disposeHandler: false);
    }
}

internal static class OAuthTestHosts
{
    extension(CustomWebApplicationFactory factory)
    {
        /// <summary>
        /// The app with <paramref name="provider"/> configured with a test client ID and secret, and its named HTTP
        /// client answered by <paramref name="handler"/> instead of the real provider.
        /// </summary>
        public WebApplicationFactory<Program> WithProvider(OAuthProvider provider, HttpMessageHandler handler) =>
            factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"OAuth:{provider}:ClientId"] = "test-client-id",
                    [$"OAuth:{provider}:ClientSecret"] = "test-client-secret",
                }));

                builder.ConfigureTestServices(services => services
                    .AddHttpClient($"{provider}OAuth")
                    .ConfigurePrimaryHttpMessageHandler(() => handler));
            });
    }
}
