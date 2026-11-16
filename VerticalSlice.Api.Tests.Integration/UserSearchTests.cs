using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace VerticalSlice.Api.Tests.Integration;

public class UserSearchTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Search_matches_the_start_of_first_name_last_name_or_email_only()
    {
        // Unique values, because the tests share an in-memory database.
        var unique = Guid.NewGuid().ToString("N");
        var firstName = $"F{unique}";
        var lastName = $"L{unique}";
        var email = $"e{unique}@example.com";

        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var dbContext = services.GetRequiredService<ApplicationDbContext>();

        dbContext.Add(ApplicationUser.Create(firstName, lastName, email, "+254700000000", "hash"));

        // The base method: nothing here needs the audit fields or domain events.
        await ((DbContext)dbContext).SaveChangesAsync();

        var handler = new UserGetListQueryHandler(dbContext, services.GetRequiredService<AutoMapper.IConfigurationProvider>());

        async Task<int> Search(string term)
        {
            var response = await handler.Handle(new UserGetListQuery(null, SearchTerm: term), CancellationToken.None);

            return response.Data.Count();
        }

        (await Search(firstName)).Should().Be(1);
        (await Search(lastName)).Should().Be(1);
        (await Search(email)).Should().Be(1);
        (await Search(unique)).Should().Be(0, "text in the middle of a value doesn't match");
    }
}
