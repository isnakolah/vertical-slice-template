using Microsoft.AspNetCore.Mvc.Testing;

namespace VerticalSlice.Api.Tests.Integration.Web;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder
            .UseEnvironment("IntegrationTest")
            .UseContentRoot(Directory.GetCurrentDirectory())
            .ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddJsonFile("appsettings.IntegrationTest.json", optional: true);

                // Lets a run point at its own database, such as a container with a generated password.
                configBuilder.AddEnvironmentVariables();
            });
    }

    /// <summary>
    /// A host on the in-memory database named <paramref name="database"/>, with <paramref name="settings"/>. A unique name
    /// gives a test that changes what others read (a kill switch, a feature's stored state) a database of its own; one
    /// name for two hosts gives two servers on one database. <c>UseSetting</c> can't do this: the API loads <c>.env</c>
    /// into the environment, and the environment, added above, would win. These settings are added after it.
    /// </summary>
    public WebApplicationFactory<Program> WithOwnDatabase(
        string database,
        IReadOnlyDictionary<string, string?>? settings = null,
        Action<IWebHostBuilder>? configure = null) =>
        WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configBuilder) => configBuilder.AddInMemoryCollection(
                new Dictionary<string, string?>(settings ?? new Dictionary<string, string?>())
                {
                    ["DevDatabase:Name"] = database,
                }));

            configure?.Invoke(builder);
        });
}
