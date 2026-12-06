using System.Security.Claims;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Http;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// <see cref="CurrentUserService"/> is shared by everything in a request and parses each ID claim once, while still
/// answering for whichever principal is there when it's read.
/// </summary>
public class CurrentUserServiceTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    private static readonly ApplicationUserId UserA = new ApplicationUserId(41);
    private static readonly ApplicationUserId UserB = new ApplicationUserId(42);
    private static readonly OrganizationId Organization = new OrganizationId(7);

    private static (CurrentUserService Service, HttpContextAccessor Accessor) Service(ClaimsPrincipal? user)
    {
        HttpContextAccessor accessor = new HttpContextAccessor();

        if (user is not null)
            accessor.HttpContext = new DefaultHttpContext { User = user };

        return (new CurrentUserService(accessor), accessor);
    }

    [Fact(DisplayName = "Current user: the user and organization IDs are each parsed once, however often they're read")]
    public void Ids_AreParsedOnce()
    {
        CountingPrincipal user = new CountingPrincipal(UserA, Organization);
        (CurrentUserService service, _) = Service(user);

        for (int read = 0; read < 5; read++)
        {
            service.UserId.Should().Be(UserA);
            service.OrganizationId.Should().Be(Organization);
        }

        user.Lookups(ClaimTypes.NameIdentifier).Should().Be(1);
        user.Lookups("organizationId").Should().Be(1);
    }

    [Fact(DisplayName = "Current user: a read under a new principal, as after authentication runs, parses that one")]
    public void NewPrincipal_IsParsedAgain()
    {
        (CurrentUserService service, HttpContextAccessor accessor) = Service(new ClaimsPrincipal(new ClaimsIdentity()));

        service.UserId.HasValue.Should().BeFalse("nobody is signed in yet");

        accessor.HttpContext!.User = new CountingPrincipal(UserB, Organization);

        service.UserId.Should().Be(UserB);
        service.OrganizationId.Should().Be(Organization);
    }

    [Fact(DisplayName = "Current user: with no HttpContext, as in a background scope once the request has ended, there's nobody")]
    public void NoHttpContext_IsNobody()
    {
        (CurrentUserService service, HttpContextAccessor accessor) = Service(new CountingPrincipal(UserA, Organization));

        service.UserId.Should().Be(UserA);

        accessor.HttpContext = null;

        service.UserId.HasValue.Should().BeFalse("a value parsed earlier mustn't outlive the request it came from");
        service.OrganizationId.HasValue.Should().BeFalse();
        service.Name.Should().BeEmpty();
        service.RolesIDs.Should().BeEmpty();
    }

    [Fact(DisplayName = "Current user: one instance per scope, so a request's filters, access checks and queries share its parsed IDs")]
    public void IsScoped()
    {
        using IServiceScope first = _factory.Services.CreateScope();
        using IServiceScope second = _factory.Services.CreateScope();

        ICurrentUserService service = first.ServiceProvider.GetRequiredService<ICurrentUserService>();

        first.ServiceProvider.GetRequiredService<ICurrentUserService>().Should().BeSameAs(service);
        second.ServiceProvider.GetRequiredService<ICurrentUserService>().Should().NotBeSameAs(service);
    }

    [Fact(DisplayName = "Current user: a scope made outside a request, as the event publisher's are, has nobody signed in and tenant queries still fail loudly")]
    public void BackgroundScope_HasNobody()
    {
        using IServiceScope scope = _factory.Services.CreateScope();

        scope.ServiceProvider.GetRequiredService<ICurrentUserService>().UserId.HasValue.Should().BeFalse();

        ApplicationDbContext dbContext = (ApplicationDbContext)scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Action tenantQuery = () => _ = dbContext.GetQueryable<Organization>().ToList();

        tenantQuery.Should().Throw<InvalidOperationException>().WithMessage("*no user is signed in*");
    }

    /// <summary>A signed-in principal that counts how often each claim is looked up.</summary>
    private sealed class CountingPrincipal(ApplicationUserId userId, OrganizationId organizationId)
        : ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim("organizationId", organizationId.ToString()),
            ],
            authenticationType: "Test"))
    {
        private readonly Dictionary<string, int> _lookups = [];

        public int Lookups(string claimType) => _lookups.GetValueOrDefault(claimType);

        public override Claim? FindFirst(string type)
        {
            _lookups[type] = Lookups(type) + 1;

            return base.FindFirst(type);
        }
    }
}
