using VerticalSlice.Api.Features.Auth.Commands;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.Commands;
using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Commands;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Tests.Integration.ValidationRules;

/// <summary>
/// Each feature's request rules, checked the way the endpoint checks them: <c>Validation.Check(request)</c> on the
/// whole request, so keys come out as the client sees them. No HTTP or database. Rules a database decides, such
/// as a taken email, are the handlers' and are covered by the endpoint tests.
/// </summary>
public class FeatureRulesTests
{
    private static UserCreateRequestDTO NewUser(string email = "ada@example.com", string phoneNumber = "+15550100000") => new()
    {
        FirstName = "Ada",
        LastName = "Lovelace",
        Email = email,
        Password = "Analytical1!",
        PhoneNumber = phoneNumber,
    };

    private static AddressCreateDTO Address(bool isPrimary = true, string postalCode = "12345") => new()
    {
        IsPrimary = isPrimary,
        Type = "Office",
        Street = "1 Main St",
        City = "Springfield",
        State = "IL",
        PostalCode = postalCode,
        Country = "US",
    };

    private static OrganizationCreateRequestDTO NewOrganization(params AddressCreateDTO[] addresses) => new()
    {
        Name = "Acme",
        Slug = "acme",
        Status = OrganizationStatus.Active,
        Addresses = addresses.Length > 0 ? addresses : [Address()],
    };

    [Fact(DisplayName = "Users: a valid registration breaks no rules")]
    public void Registration_Valid() =>
        Validation.Check(new SoloUserCreateCommand(NewUser())).ShouldBeValid();

    [Fact(DisplayName = "Users: a registration's errors are keyed at the body's root, as the client sent them")]
    public void Registration_KeysAtBodyRoot()
    {
        ValidationErrors errors = Validation.Check(new SoloUserCreateCommand(NewUser(email: "not-an-email", phoneNumber: "012")));

        errors.ShouldHaveError("email", "Email must be a valid email address.");
        errors.ShouldHaveError("phoneNumber", "Phone number must be a valid phone number.");
    }

    [Fact(DisplayName = "Users: spaces around an email or phone number are ignored, as the handler trims them")]
    public void Registration_IgnoresSurroundingSpaces() =>
        Validation.Check(new SoloUserCreateCommand(NewUser(email: "  ada@example.com ", phoneNumber: " +15550100000 "))).ShouldBeValid();

    [Fact(DisplayName = "Users: a password lists every requirement it misses")]
    public void Registration_PasswordChecklist()
    {
        ValidationErrors errors = Validation.Check(new SoloUserCreateCommand(NewUser() with { Password = "short" }));

        errors.ShouldHaveError("password",
            "Password must be 8 to 100 characters.",
            "Password must contain an upper case letter.",
            "Password must contain a number.",
            "Password must contain a special character.");
    }

    [Fact(DisplayName = "Users: a profile image must be an absolute http or https URL")]
    public void ProfileUpdate_ImageUrl()
    {
        UserUpdateRequestDTO update = new UserUpdateRequestDTO
        {
            FirstName = "Ada",
            LastName = "Lovelace",
            Email = "ada@example.com",
            PhoneNumber = "+15550100000",
            ProfileImageUrl = "ftp://example.com/me.png",
        };

        Validation.Check(new SoloUserUpdateCommand(new ApplicationUserId(1), update))
            .ShouldHaveError("profileImageUrl", "Profile image url must be an absolute http or https URL.");
    }

    [Fact(DisplayName = "Users: a route ID that's empty is reported under its route name")]
    public void RouteId_Empty() =>
        Validation.Check(new UserActivateCommand(default)).ShouldHaveError("id", "Id must not be empty.");

    [Fact(DisplayName = "Organizations: a nested user's errors are keyed under the member that holds it")]
    public void OrganizationUser_NestedKeys()
    {
        OrganizationUserCreateDTO dto = new OrganizationUserCreateDTO
        {
            OrganizationEmail = "ada@acme.example",
            OrganizationPhone = "123",
            RoleId = "role",
            NewUser = NewUser(email: "nope"),
        };

        ValidationErrors errors = Validation.Check(new OrganizationUserCreateCommand(default, dto));

        errors.ShouldHaveError("newUser.email", "Email must be a valid email address.");
        errors.ShouldHaveError("organizationPhone", "Organization phone must be a valid phone number.");
    }

    [Fact(DisplayName = "Organizations: a missing nested object is required, and the parent's own rules wait for it")]
    public void OrganizationUser_MissingNewUser()
    {
        OrganizationUserCreateDTO dto = new OrganizationUserCreateDTO
        {
            OrganizationEmail = "",
            OrganizationPhone = "",
            RoleId = "role",
            NewUser = null!,
        };

        ValidationErrors errors = Validation.Check(new OrganizationUserCreateCommand(default, dto));

        errors.ShouldHaveError("newUser", "New user is required.");
        errors.ShouldHaveNoErrorFor("organizationEmail");
    }

    [Fact(DisplayName = "Organizations: each address is checked, and keyed by its position")]
    public void Organization_AddressKeys()
    {
        ValidationErrors errors = Validation.Check(new OrganizationCreateCommand(NewOrganization(Address(), Address(isPrimary: false, postalCode: "ABC"))));

        errors.ShouldHaveError("addresses[1].postalCode", "Postal code must be a valid postal code, such as 12345 or 12345-6789.");
        errors.ShouldHaveNoErrorFor("addresses[0].postalCode");
    }

    [Fact(DisplayName = "Organizations: exactly one address is primary")]
    public void Organization_OnePrimaryAddress() =>
        Validation.Check(new OrganizationCreateCommand(NewOrganization(Address(), Address())))
            .ShouldHaveError("addresses", "Exactly one address must be marked as primary.");

    [Fact(DisplayName = "Organizations: optional fields are only checked when given")]
    public void Organization_OptionalFields()
    {
        Validation.Check(new OrganizationCreateCommand(NewOrganization())).ShouldBeValid();

        ValidationErrors errors = Validation.Check(new OrganizationCreateCommand(NewOrganization() with
        {
            WebsiteUrl = "acme",
            ContactEmail = "acme",
            Slug = "Not A Slug",
        }));

        errors.ShouldHaveError("websiteUrl", "Website URL must be an absolute http or https URL.");
        errors.ShouldHaveError("contactEmail", "Contact email must be a valid email address.");
        errors.ShouldHaveError("slug");
    }

    [Fact(DisplayName = "Auth: a provider login needs a code and an absolute redirect URI")]
    public void ProviderLogin_Request()
    {
        ValidationErrors errors = Validation.Check(new LoginWithProviderCommand(OAuthProvider.Google, new LoginWithProviderRequestDTO { Code = "", RedirectUri = "/callback" }));

        errors.ShouldHaveError("code", "Authorization code must not be empty.");
        errors.ShouldHaveError("redirectUri", "Redirect URI must be an absolute http or https URL.");
    }

    [Fact(DisplayName = "Auth: a provider number with no name is refused, as routes bind any number into an enum")]
    public void ProviderLogin_UnknownProvider() =>
        Validation.Check(new LoginWithProviderCommand((OAuthProvider)99, new LoginWithProviderRequestDTO { Code = "code", RedirectUri = "https://app.example/callback" }))
            .ShouldHaveError("provider", "OAuth provider must be one of the allowed values.");

    [Fact(DisplayName = "Auth: a missing refresh token is refused before any lookup; a malformed one isn't, it's a 401 like any other that doesn't work")]
    public void RefreshToken_Missing()
    {
        Validation.Check(new RefreshAccessTokenCommand(new RefreshTokenRequestDTO { RefreshToken = "" }))
            .ShouldHaveError("refreshToken", "Refresh token must not be empty.");
        Validation.Check(new RefreshAccessTokenCommand(new RefreshTokenRequestDTO { RefreshToken = "abc" })).ShouldBeValid();
    }

    [Fact(DisplayName = "Auth: each unknown permission type is reported by position")]
    public void PermissionCreate_TypesByPosition()
    {
        PermissionCreateRequestDTO dto = new PermissionCreateRequestDTO
        {
            Name = "Reports",
            Description = "Read reports",
            RoleId = null,
            PermissionTypes = [nameof(PermissionType.RoleBased), "Teleport"],
        };

        ValidationErrors errors = Validation.Check(new PermissionCreateCommand(dto));

        errors.ShouldHaveError("permissionTypes[1]", "Permission types item 2 must be a valid permission type.");
        errors.ShouldHaveNoErrorFor("permissionTypes[0]");
    }

    [Fact(DisplayName = "Auth: an unknown permission toggle is named in its message")]
    public void PermissionUpdate_UnknownToggle()
    {
        PermissionUpdateRequestDTO dto = new PermissionUpdateRequestDTO
        {
            Description = "Read reports",
            PermissionTypeToggles = new() { [nameof(PermissionType.RoleBased)] = true, ["Teleport"] = false },
        };

        Validation.Check(new PermissionUpdateCommand(default, dto))
            .ShouldHaveError("permissionTypeToggles", "'Teleport' is not a supported permission type.");
    }
}
