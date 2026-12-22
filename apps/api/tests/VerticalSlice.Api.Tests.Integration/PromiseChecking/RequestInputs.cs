using CsCheck;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.DTOs;
using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>A request body, described for failures, and how to make it for a world.</summary>
/// <param name="Description">The body as a short phrase, such as <c>"title \" ab \", no notes"</c>.</param>
/// <param name="Make">Makes the body; a world gives it unique emails and the addresses of the people in it.</param>
internal sealed record BodySpec(string Description, Func<PromiseWorld, object> Make)
{
    public override string ToString() => Description;
}

/// <summary>
/// Generates valid request bodies and route values. Valid, because what a request does with invalid input is its
/// validation's to promise, and the request promise tests are about what it does with input it accepts.
/// </summary>
internal static class RequestInputs
{
    private const string NewPassword = "Correct-Horse-7";

    private static readonly Dictionary<Type, Gen<BodySpec>> Bodies = new()
    {
        [typeof(TodoCreateDTO)] = Gen.Select(Text(1, 20), OptionalText(30), (title, notes) => Body(
            $"title \"{title}\", notes {Show(notes)}",
            _ => new TodoCreateDTO { Title = title, Notes = notes })),

        [typeof(TodoPatchDTO)] = Gen.Select(Gen.Bool, Text(1, 20), Gen.Int[0, 2], OptionalText(30), (setTitle, title, notesSent, notes) => Body(
            $"{(setTitle ? $"title \"{title}\"" : "no title")}, {notesSent switch { 0 => "no notes", 1 => "notes null", _ => $"notes {Show(notes)}" }}",
            _ => new TodoPatchDTO
            {
                Title = setTitle ? title : default(Optional<string>),
                Notes = notesSent switch { 0 => default, 1 => new Optional<string?>(null), _ => notes },
            })),

        [typeof(TodoDueDateDTO)] = OptionalDate.Select(dueDate => Body(
            $"due {dueDate?.ToString("yyyy-MM-dd") ?? "null"}",
            _ => new TodoDueDateDTO { DueDate = dueDate })),

        [typeof(UserPatchRequestDTO)] = Gen.Select(Gen.Int[0, 15], Text(1, 20), Text(1, 20), (sent, first, last) => Body(
            $"fields sent: {sent:b4} (phone, email, last, first)",
            world => new UserPatchRequestDTO
            {
                FirstName = (sent & 1) != 0 ? first : default(Optional<string>),
                LastName = (sent & 2) != 0 ? last : default(Optional<string>),
                Email = (sent & 4) != 0 ? $"{world.Unique()}@patched.example" : default(Optional<string>),
                PhoneNumber = (sent & 8) != 0 ? PromiseWorld.UniquePhone() : default(Optional<string>),
            })),

        [typeof(UserUpdateRequestDTO)] = Gen.Select(Text(1, 20), Text(1, 20), (first, last) => Body(
            $"\"{first}\" \"{last}\"",
            world => new UserUpdateRequestDTO
            {
                FirstName = first,
                LastName = last,
                Email = $"{world.Unique()}@replaced.example",
                PhoneNumber = PromiseWorld.UniquePhone(),
                ProfileImageUrl = "https://app.example.com/people/someone.png",
            })),

        [typeof(UserCreateRequestDTO)] = Gen.Select(Text(1, 20), Text(1, 20), (first, last) => Body(
            $"\"{first}\" \"{last}\"",
            world => NewUser(world, first, last))),

        [typeof(OrganizationCreateRequestDTO)] = Gen.Select(Text(1, 30), OptionalText(40), Gen.Int[0, 2], Gen.Bool, (name, description, status, contact) => Body(
            $"\"{name}\", {(OrganizationStatus)status}, {(contact ? "with" : "no")} contact details",
            world => new OrganizationCreateRequestDTO
            {
                Name = name,
                Slug = world.Unique(),
                Description = description,
                Status = (OrganizationStatus)status,
                ContactEmail = contact ? $"{world.Unique()}@organization.example" : null,
                ContactPhone = contact ? PromiseWorld.UniquePhone() : null,
                Addresses =
                [
                    new AddressCreateDTO
                    {
                        Primary = true, Type = "Office", Street = "1 Main Street", City = "Springfield", State = "IL",
                        PostalCode = "62701", Country = "US",
                    },
                ],
            })),

        [typeof(OrganizationUserCreateDTO)] = Gen.Select(Text(1, 20), Text(1, 20), (first, last) => Body(
            $"\"{first}\" \"{last}\"",
            world => new OrganizationUserCreateDTO
            {
                OrganizationEmail = $"{world.Unique()}@member.example",
                OrganizationPhone = PromiseWorld.UniquePhone(),
                RoleId = null,
                NewUser = NewUser(world, first, last),
            })),

        // In the caller's organization (none named), or in one of the world's three.
        [typeof(RoleCreateDTO)] = Gen.Select(Text(1, 30), Gen.Int[-1, 2], (description, organization) => Body(
            $"described \"{description}\", {(organization < 0 ? "in the caller's organization" : $"in organization {organization + 1}")}",
            world => new RoleCreateDTO
            {
                Name = $"Role {world.Unique()}",
                Description = description,
                OrganizationId = organization < 0 ? (global::VerticalSlice.Api.Features.Organizations.Entities.OrganizationId?)null : world.Organizations[organization].Id,
            })),

        [typeof(PermissionCreateRequestDTO)] = Gen.Select(Text(1, 30), Gen.OneOf(Enum.GetNames<PermissionType>()), (description, type) => Body(
            $"described \"{description}\", {type}",
            world => new PermissionCreateRequestDTO
            {
                Name = $"Permission {world.Unique()}", Description = description, RoleId = null, PermissionTypes = [type],
            })),

        [typeof(PermissionPatchRequestDTO)] = Gen.Select(Gen.Bool, Text(1, 30), (sent, description) => Body(
            sent ? $"description \"{description}\"" : "nothing",
            _ => new PermissionPatchRequestDTO { Description = sent ? description : default(Optional<string>) })),

        [typeof(PermissionUpdateRequestDTO)] = Text(1, 30).Select(description => Body(
            $"description \"{description}\"",
            _ => new PermissionUpdateRequestDTO { Description = description })),

        [typeof(FeatureKillSwitchDTO)] = Gen.Bool.Select(active => Body(
            $"active {active}", _ => new FeatureKillSwitchDTO { Active = active })),

        [typeof(FeatureStateDTO)] = Gen.Bool.Select(enabled => Body(
            $"enabled {enabled}", _ => new FeatureStateDTO { Enabled = enabled })),

        [typeof(EmailTokenRequestDTO)] = Token.Select(token => Body(
            $"token {token}", _ => new EmailTokenRequestDTO { Token = token })),

        [typeof(RefreshTokenRequestDTO)] = Token.Select(token => Body(
            $"token {token}", _ => new RefreshTokenRequestDTO { RefreshToken = token })),

        [typeof(PasswordResetRequestDTO)] = Token.Select(token => Body(
            $"token {token}", _ => new PasswordResetRequestDTO { Token = token, NewPassword = NewPassword })),

        [typeof(LoginWithProviderRequestDTO)] = Token.Select(code => Body(
            $"code {code}", _ => new LoginWithProviderRequestDTO { Code = code, RedirectUri = "https://app.example.com/signed-in" })),

        // Someone's address in the world, or nobody's: the answer must not tell them apart.
        [typeof(EmailAddressRequestDTO)] = Gen.Int[0, 5].Select(person => Body(
            person < 5 ? $"the address of person {person}" : "an address nobody has",
            world => new EmailAddressRequestDTO { Email = person < 5 ? world.People[person].Email : $"{world.Unique()}@nobody.example" })),

        // Never the world's password: a guess, at someone's address or nobody's.
        [typeof(LoginWithEmailPasswordRequestDTO)] = Gen.Select(Gen.Int[0, 5], Token, (person, guess) => Body(
            $"{(person < 5 ? $"the address of person {person}" : "an address nobody has")}, password guess {guess}",
            world => new LoginWithEmailPasswordRequestDTO
            {
                Email = person < 5 ? world.People[person].Email : $"{world.Unique()}@nobody.example",
                Password = $"Guess-{guess}",
            })),
    };

    private static Gen<string> Token => Gen.Char["abcdefXYZ0123456789"].Array[8, 40].Select(chars => new string(chars));

    /// <summary>Returns a generator of text of a length, with spaces inside and around it, never blank.</summary>
    /// <param name="minLength">The fewest characters, inclusive.</param>
    /// <param name="maxLength">The most characters, inclusive.</param>
    public static Gen<string> Text(int minLength, int maxLength) =>
        Gen.Char["abyz "].Array[minLength, maxLength].Select(chars => new string(chars)).Where(text => !string.IsNullOrWhiteSpace(text));

    /// <summary>Returns a generator of optional text: <see langword="null"/>, blank, or text with spaces around it.</summary>
    /// <param name="maxLength">The most characters, inclusive.</param>
    public static Gen<string?> OptionalText(int maxLength) =>
        Gen.Frequency((1, Gen.Const<string?>(() => null)), (1, Gen.Const<string?>("  ")), (3, Text(1, maxLength).Select(text => (string?)text)));

    /// <summary>Gets a generator of optional dates: <see langword="null"/>, or a day in 2026.</summary>
    public static Gen<DateOnly?> OptionalDate =>
        Gen.Int[-1, 364].Select(day => day < 0 || day % 4 == 0 ? (DateOnly?)null : new DateOnly(2026, 1, 1).AddDays(day));

    /// <summary>Returns a generator of bodies of a type.</summary>
    /// <param name="dto">The body's type, such as <c>typeof(TodoCreateDTO)</c>.</param>
    public static Gen<BodySpec> Body(Type dto) =>
        Bodies.TryGetValue(dto, out Gen<BodySpec>? bodies)
            ? bodies
            : throw new NotSupportedException($"There's no generator of {dto.Name} bodies for request promises: add one to {nameof(RequestInputs)}.");

    /// <summary>Returns a generator of the values a route parameter of a type takes, other than an entity's ID.</summary>
    /// <param name="type">The parameter's type, such as an enum.</param>
    public static Gen<object> RouteValue(Type type) =>
        type.IsEnum
            ? Gen.OneOf(Enum.GetValues(type).Cast<object>().ToArray())
            : throw new NotSupportedException($"There's no generator of {type.Name} route values for request promises: add one to {nameof(RequestInputs)}.");

    private static UserCreateRequestDTO NewUser(PromiseWorld world, string first, string last) => new()
    {
        FirstName = first,
        LastName = last,
        Email = $"{world.Unique()}@new.example",
        Password = NewPassword,
        PhoneNumber = PromiseWorld.UniquePhone(),
    };

    private static BodySpec Body(string description, Func<PromiseWorld, object> make) => new(description, make);

    private static string Show(string? text) => text is null ? "null" : $"\"{text}\"";
}
