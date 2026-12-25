using VerticalSlice.Api.Features.Todos.Commands;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Tests.Integration.ValidationRules;

/// <summary>The rules, their messages and keys, and the generated validators. No HTTP or database.</summary>
public class RulesTests
{
    private static readonly DateTime FixedNow = new(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc);

    [Fact(DisplayName = "Validation: a message is the field's label followed by the requirement")]
    public void Message_IsLabelAndRequirement()
    {
        ValidationErrors errors = Validation.Check(new Profile { FirstName = "" });

        errors.ShouldHaveError("firstName", "First name must not be empty.");
    }

    [Fact(DisplayName = "Validation: a field stops at its first failing rule")]
    public void Field_StopsAtFirstFailure()
    {
        // Empty breaks NotEmpty; MinLength would fail too, but isn't reported.
        ValidationErrors errors = Validation.Check(new Profile { FirstName = "", Nickname = "" });

        errors.ShouldHaveError("firstName", "First name must not be empty.");
        errors.ByField["firstName"].Should().ContainSingle();
    }

    [Fact(DisplayName = "Validation: limits appear in messages")]
    public void Limits_AppearInMessages()
    {
        ValidationErrors errors = Validation.Check(new Profile { FirstName = new string('a', 51) });

        errors.ShouldHaveError("firstName", "First name must be 50 characters or fewer.");
    }

    [Fact(DisplayName = "Validation: a policy reports every requirement that fails")]
    public void Policy_ReportsEveryFailure()
    {
        ValidationErrors errors = Validation.Check(new Profile { Password = "abc" });

        errors.ShouldHaveError("password",
            "Password must be 8 to 100 characters.",
            "Password must contain an upper case letter.",
            "Password must contain a number.",
            "Password must contain a special character.");
    }

    [Fact(DisplayName = "Validation: an empty password is one error, not the whole checklist")]
    public void Policy_EmptyIsOneError()
    {
        ValidationErrors errors = Validation.Check(new Profile { Password = "" });

        errors.ShouldHaveError("password", "Password must not be empty.");
    }

    [Fact(DisplayName = "Validation: a SensitiveString is keyed by its property, and its value never appears")]
    public void SensitiveString_KeyedByPropertyWithoutValue()
    {
        ValidationErrors errors = Validation.Check(new Profile { Email = "not-an-email" });

        errors.ShouldHaveError("email", "Email address must be a valid email address.");
        errors.ToString().Should().NotContain("not-an-email");
    }

    [Fact(DisplayName = "Validation: a custom message replaces the whole sentence")]
    public void CustomMessage_ReplacesSentence()
    {
        ValidationErrors errors = Validation.Check(new Profile { Nickname = "a" });

        errors.ShouldHaveError("nickname", "Pick a nickname of at least 3 characters.");
    }

    [Fact(DisplayName = "Validation: another field reads by name, a constant by value")]
    public void Comparisons_DescribeTheOtherSide()
    {
        ValidationErrors errors = Validation.Check(new Booking { StartDate = new DateOnly(2026, 12, 10), EndDate = new DateOnly(2026, 12, 1), Guests = 0 }, FixedNow);

        errors.ShouldHaveError("endDate", "End date must be after start date.");
        errors.ShouldHaveError("guests", "Guests must be greater than 0.");
    }

    [Fact(DisplayName = "Validation: rules compare against the clock they're given")]
    public void Clock_IsTheOneGiven()
    {
        Booking booking = new Booking { StartDate = new DateOnly(2026, 11, 20), Guests = 1 };

        Validation.Check(booking, FixedNow).ShouldHaveError("startDate", "Start date must be after today.");
        Validation.Check(booking, FixedNow.AddDays(-1)).ShouldBeValid();
    }

    [Fact(DisplayName = "Validation: optional values are only checked when given")]
    public void OptionalValues_CheckedWhenGiven()
    {
        Validation.Check(new Booking { StartDate = new DateOnly(2026, 12, 1), EndDate = null, Guests = 1 }, FixedNow).ShouldBeValid();
    }

    [Fact(DisplayName = "Validation: collection items are keyed by index")]
    public void CollectionItems_KeyedByIndex()
    {
        ValidationErrors errors = Validation.Check(new Profile { Tags = ["ok", "", "fine"] });

        errors.ShouldHaveError("tags[1]", "Tags item 2 must not be empty.");
        errors.ShouldHaveNoErrorFor("tags[0]");
    }

    [Theory(DisplayName = "Validation: OneOf takes an enum's names, and null")]
    [InlineData(null)]
    [InlineData("Monday")]
    public void OneOf_TakesNames(string? day)
    {
        Rules rules = new Rules();

        rules.For(day).OneOf<DayOfWeek>();

        rules.Errors.ShouldBeValid();
    }

    [Theory(DisplayName = "Validation: OneOf refuses anything else, and lists the names")]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("monday")]
    [InlineData("Someday")]
    public void OneOf_RefusesOtherText(string? day)
    {
        Rules rules = new Rules();

        rules.For(day).OneOf<DayOfWeek>();

        rules.Errors.ShouldHaveError("day", "Day must be one of Sunday, Monday, Tuesday, Wednesday, Thursday, Friday, Saturday.");
    }

    [Fact(DisplayName = "Validation: a nested object's fields are keyed under it")]
    public void NestedObject_KeyedUnderIt()
    {
        ValidationErrors errors = Validation.Check(new Profile { Address = new Address { City = "" } });

        errors.ShouldHaveError("address.city", "City must not be empty.");
    }

    [Fact(DisplayName = "Validation: conditions are plain C#")]
    public void Conditions_ArePlainCode()
    {
        Validation.Check(new Profile { IsCompany = false }).ShouldBeValid();
        Validation.Check(new Profile { IsCompany = true }).ShouldHaveError("companyName", "Company name must not be empty.");
    }

    [Fact(DisplayName = "Validation: generated validators leave the [FromBody] member out of keys")]
    public void Generated_BodyMemberLeftOutOfKeys()
    {
        ValidationErrors errors = Validation.Check(new TodoCreateCommand(new TodoCreateDTO { Title = "" }));

        errors.ShouldHaveError("title", "Title must not be empty.");
    }

    [Fact(DisplayName = "Validation: generated validators report a null non-nullable member as required")]
    public void Generated_NullMemberIsRequired()
    {
        ValidationErrors errors = Validation.Check(new TodoCreateDTO { Title = null! });

        errors.ShouldHaveError("title", "Title is required.");
    }

    [Fact(DisplayName = "Validation: a request's own rules and its body's rules both run")]
    public void Generated_RequestAndBodyRulesBothRun()
    {
        ValidationErrors errors = Validation.Check(new TodoUpdateCommand(default, new TodoCreateDTO { Title = new string('a', 201) }));

        errors.ShouldHaveError("id", "Id must not be empty.");
        errors.ShouldHaveError("title", "Title must be 200 characters or fewer.");
    }

    [Fact(DisplayName = "Validation: a valid request allocates nothing beyond its Rules")]
    public void ValidRequest_AllocatesOnlyRules()
    {
        TodoUpdateCommand request = new TodoUpdateCommand((TodoId)1, new TodoCreateDTO { Title = "Title", Notes = "Notes" });

        Validation.Check(request, FixedNow); // JIT and static setup.

        long before = GC.GetAllocatedBytesForCurrentThread();
        ValidationErrors errors = Validation.Check(request, FixedNow);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        errors.ShouldBeValid();
        allocated.Should().BeLessThanOrEqualTo(64, "only the Rules instance should be allocated");
    }

    [Fact(DisplayName = "Validation: Rules collect a handler's database clashes for one 409")]
    public void Rules_CollectClashesForConflict()
    {
        Rules clashes = new Rules();
        clashes.Add("User.Email", "Email is already in use.");
        clashes.Add("User.PhoneNumber", "Phone number is already in use.");

        clashes.Errors.ShouldHaveError("user.email", "Email is already in use.");
        clashes.Errors.ShouldHaveError("user.phoneNumber", "Phone number is already in use.");
    }

    private sealed record Profile : IValidatable
    {
        public string FirstName { get; init; } = "Ada";
        public string? Nickname { get; init; }
        public SensitiveString Email { get; init; } = "ada@example.com";
        public SensitiveString Password { get; init; } = "Correct-Horse-1";
        public string[] Tags { get; init; } = [];
        public Address? Address { get; init; }
        public bool IsCompany { get; init; }
        public string? CompanyName { get; init; }

        public void Validate(Rules rules)
        {
            rules.For(FirstName).NotEmpty().MaxLength(50);
            rules.For(Nickname).MinLength(3, "Pick a nickname of at least 3 characters.");
            rules.For(Email, label: "Email address").NotEmpty().Email();
            rules.For(Password).Password();
            rules.ForEach(Tags, tag => tag.NotEmpty().MaxLength(30));
            rules.Validate(Address);

            if (IsCompany)
                rules.For(CompanyName).NotEmpty();
        }
    }

    private sealed record Address : IValidatable
    {
        public string City { get; init; } = "London";

        public void Validate(Rules rules) => rules.For(City).NotEmpty();
    }

    private sealed record Booking : IValidatable
    {
        public DateOnly StartDate { get; init; }
        public DateOnly? EndDate { get; init; }
        public int Guests { get; init; }

        public void Validate(Rules rules)
        {
            rules.For(StartDate).After(rules.Today);
            rules.For(EndDate).After(StartDate);
            rules.For(Guests).GreaterThan(0);
        }
    }
}
