using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
// The app's global alias for what IEmailService.SendAsync returns; global aliases don't cross assemblies.
using SendEmailErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.EmailErrors.RecipientInvalid,
    VerticalSlice.Api.EmailErrors.SubjectMissing,
    VerticalSlice.Api.EmailErrors.NotConfigured,
    VerticalSlice.Api.EmailErrors.SendFailed>;

namespace VerticalSlice.Api.Tests.Integration.Features.Seeding;

/// <summary>
/// The seed command, on an in-memory database seeded at startup (<c>DevDatabase:Seed:Size</c>): its accounts sign in, its
/// todos are real to-do titles spread over time, and nobody is emailed for the thousand accounts it adds.
/// </summary>
public class SeedCommandTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Seed-Tests-3141";

    private static readonly ConcurrentQueue<string> Emails = new ConcurrentQueue<string>();

    // One seeded database for the class: seeding takes a few seconds.
    private readonly WebApplicationFactory<Program> _seeded = factory.WithOwnDatabase(
        database: "seed-command-tests",
        settings: new Dictionary<string, string?>
        {
            ["DevDatabase:Seed:Size"] = "small",
            ["DevDatabase:Seed:Password"] = Password,
        },
        configure: builder => builder.ConfigureTestServices(services => services.AddSingleton<IEmailService>(new RecordingEmailService())));

    [Fact(DisplayName = "Seed: the owner signs in to the largest organization, and sees its todos newest first")]
    public async Task Owner_SignsIn_AndListsTodos()
    {
        HttpClient client = await SignedInAsync("seed.owner@example.com");

        HttpResponseMessage me = await client.GetAsync(Routes.Users.Current);
        me.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel owner = (await me.Content.ReadResourceAsync<UserViewModel>())!;
        owner.Role.Should().Be("Owner");
        owner.EmailVerified.Should().BeTrue();

        HttpResponseMessage response = await client.GetAsync($"{Routes.Todos.Collection}?limit=100");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement page = await response.Content.ReadFromJsonAsync<JsonElement>();
        JsonElement[] todos = [.. page.GetProperty("data").EnumerateArray()];

        todos.Should().HaveCount(100);
        page.TryGetProperty("nextCursor", out _).Should().BeTrue(because: "the largest organization has thousands of todos");
        todos.Should().OnlyContain(todo => todo.GetProperty("title").GetString()!.Length > 0 && char.IsUpper(todo.GetProperty("title").GetString()![0]));

        DateTime[] created = [.. todos.Select(todo => todo.GetProperty("createdAt").GetDateTime())];
        created.Should().BeInDescendingOrder();
        created[0].Should().BeAfter(DateTime.UtcNow.AddDays(-30), because: "the newest todos were created in the last few weeks");
    }

    [Fact(DisplayName = "Seed: a member of the largest organization signs in with the same password")]
    public async Task Member_SignsIn()
    {
        HttpClient client = await SignedInAsync("seed.member@example.com");

        HttpResponseMessage me = await client.GetAsync(Routes.Users.Current);
        me.StatusCode.Should().Be(HttpStatusCode.OK);
        (await me.Content.ReadResourceAsync<UserViewModel>())!.Role.Should().Be("Member");
    }

    [Fact(DisplayName = "Seed: no account it adds is emailed")]
    public async Task SeededAccounts_AreNotEmailed()
    {
        await SignedInAsync("seed.owner@example.com");

        Emails.Should().BeEmpty(because: "the seeded accounts' events go nowhere");
    }

    private async Task<HttpClient> SignedInAsync(string email)
    {
        HttpClient client = _seeded.CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password });
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());

        LoginResponseDTO login = (await response.Content.ReadResourceAsync<LoginResponseDTO>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        return client;
    }

    private sealed class RecordingEmailService : IEmailService
    {
        public Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage)
        {
            Emails.Enqueue(toEmail);

            return Task.FromResult<SendEmailErrors?>(null);
        }
    }
}
