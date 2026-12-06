using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Queries;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration;

public class UserSearchTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Search_matches_the_start_of_first_name_last_name_or_email_only()
    {
        // Unique values, because the tests share an in-memory database.
        string unique = Guid.NewGuid().ToString("N");
        string firstName = $"F{unique}";
        string lastName = $"L{unique}";
        string email = $"e{unique}@example.com";

        using IServiceScope scope = factory.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;
        ApplicationDbContext dbContext = services.GetRequiredService<ApplicationDbContext>();

        ApplicationUser user = ApplicationUser.Create(firstName, lastName, email, "+254700000000", "hash");
        dbContext.Add(user);

        // The base method: nothing here needs the audit fields or domain events.
        await ((DbContext)dbContext).SaveChangesAsync();

        UserGetListQueryHandler handler = new UserGetListQueryHandler(
            // Searching as themselves: everyone can see that much.
            new CurrentUserAccess(dbContext, new TestUser(user.Id)),
            new DataProtectionCursorCodec(new EphemeralDataProtectionProvider()));

        async Task<int> Search(string term)
        {
            (Page<UserViewModel> response, Errors<PagingErrors.InvalidCursor, RequestErrors.Invalid>? error) = await handler.HandleAsync(new UserGetListQuery(Q: term), CancellationToken.None);

            error.Should().BeNull();
            return response.Data.Count;
        }

        (await Search(firstName)).Should().Be(1);
        (await Search(lastName)).Should().Be(1);
        (await Search(email)).Should().Be(1);
        (await Search(unique)).Should().Be(0, "text in the middle of a value doesn't match");
    }
}
