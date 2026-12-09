using System.Globalization;
using Microsoft.EntityFrameworkCore.Metadata;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// Emails are compared through <see cref="ApplicationUser.NormalizedEmail"/> and its unique index, never as
/// <c>Email.ToLower()</c>, which no index can serve. Sign-in by any spelling is covered end to end in
/// <c>LoginWithEmailCommandTests</c>.
/// </summary>
public class NormalizedEmailTests
{
    [Theory(DisplayName = "NormalizedEmail: set from the email on create and on change, trimmed and lowercased")]
    [InlineData("Ann@Example.com", "ann@example.com")]
    [InlineData("  ANN@example.COM ", "ann@example.com")]
    public void NormalizedEmail_FollowsTheEmail(string email, string normalized)
    {
        ApplicationUser created = ApplicationUser.Create("Ann", "Lee", email, phoneNumber: "", passwordHash: "hash");
        ApplicationUser provider = ApplicationUser.CreateFromProvider("Ann", "Lee", email, providerName: "Google");
        ApplicationUser changed = ApplicationUser.Create("Ann", "Lee", "old@example.com", phoneNumber: "", passwordHash: "hash");
        changed.Update(email: email);

        created.NormalizedEmail.Should().Be(normalized);
        provider.NormalizedEmail.Should().Be(normalized);
        changed.NormalizedEmail.Should().Be(normalized);
    }

    [Fact(DisplayName = "NormalizedEmail: lowercasing doesn't depend on the server's culture")]
    public void NormalizeEmail_IsCultureInvariant()
    {
        CultureInfo original = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR"); // ToLower() would give a dotless "ı" here.

            ApplicationUser.NormalizeEmail("IVAN@example.com").Should().Be("ivan@example.com");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact(DisplayName = "NormalizedEmail: unique-indexed, so one account per address and lookups by it use the index")]
    public void NormalizedEmail_HasAUniqueIndex()
    {
        IEntityType user = TestDbContexts.Relational().Model.FindEntityType(typeof(ApplicationUser))!;

        user.GetIndexes().Should().ContainSingle(index =>
            index.IsUnique && index.Properties.Count == 1 && index.Properties[0].Name == nameof(ApplicationUser.NormalizedEmail));
    }

    [Fact(DisplayName = "NormalizedEmail: a clash on it is reported against the field the client sent, email")]
    public void Duplicate_OnANormalizedColumn_NamesTheSentField()
    {
        IReadOnlyList<string> reported = PersistenceOutcomeExtensions.ReportedProperties([nameof(ApplicationUser.NormalizedEmail), "PhoneNumber"]);

        reported.Should().Equal("Email", "PhoneNumber");
        new PersistenceErrors.Duplicate(reported).FieldErrors.ByField.Keys.Should().Contain("email").And.NotContain("normalizedEmail");
    }
}
