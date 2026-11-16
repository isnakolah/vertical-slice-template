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
}