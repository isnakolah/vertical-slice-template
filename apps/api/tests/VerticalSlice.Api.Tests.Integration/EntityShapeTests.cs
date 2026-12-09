using System.Reflection;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// Entities are classes, not records. A record's generated members suit a value, not something identified by its ID
/// that changes over its life: <c>ToString()</c> prints every property (an <c>ApplicationUser</c>'s
/// <c>PasswordHash</c> into a log line), <c>Equals</c> and <c>GetHashCode</c> change as properties change (losing the
/// entity in a <c>HashSet</c>), and <c>with</c> copies one past its own rules, keeping its ID.
/// </summary>
public class EntityShapeTests
{
    [Fact(DisplayName = "Entities: every mapped entity is a class, not a record")]
    public void Entities_AreNotRecords()
    {
        Type[] entities = TestDbContexts.Relational().Model.GetEntityTypes()
            .Select(entityType => entityType.ClrType)
            .Where(type => type.Assembly == typeof(Program).Assembly)
            .Distinct()
            .ToArray();

        entities.Should().NotBeEmpty();

        // The compiler gives every record a `<Clone>$` method, for `with`; a class never has one.
        entities.Where(type => type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null)
            .Select(type => type.Name)
            .Should().BeEmpty(because: "an entity's identity is its ID, so its equality, hash and ToString must not be generated from its values");
    }
}
