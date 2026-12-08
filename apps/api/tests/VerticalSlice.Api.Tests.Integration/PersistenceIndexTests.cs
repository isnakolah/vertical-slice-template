using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// The indexes hot queries rely on, read from the model the migrations are made from. Nothing opens a connection:
/// whether SQL Server picks them is a query plan, which needs a real database to show.
/// </summary>
public class PersistenceIndexTests
{
    private static IModel Model()
    {
        using ApplicationDbContext context = TestDbContexts.SqlServer();

        return context.GetService<IDesignTimeModel>().Model;
    }

    [Fact(DisplayName = "FeatureOverride: at most one live override per target, checked for every scope")]
    public void FeatureOverride_target_is_unique_among_live_rows()
    {
        IEntityType entity = Model().FindEntityType(typeof(FeatureOverride))!;

        IIndex target = entity.GetIndexes().Single(index => index.IsUnique);

        target.Properties.Select(property => property.Name).Should().Equal(
            nameof(FeatureOverride.FeatureId), nameof(FeatureOverride.Scope), nameof(FeatureOverride.OrganizationId), nameof(FeatureOverride.UserId));
        // SQL Server's default filter for nullable columns, that both are set, would leave every organization and user
        // override unchecked, as each sets only one of them.
        target.GetFilter().Should().Be("[IsDeleted] = 0");
        entity.GetIndexes().Should().NotContain(index => index.Name == "IX_FeatureOverride_Lookup",
            because: "the gate decides from memory, so nothing reads overrides per request");
    }

    [Fact(DisplayName = "FeatureOverride: a user's overrides are found by an index on UserId")]
    public void FeatureOverride_user_id_is_indexed()
    {
        IEntityType entity = Model().FindEntityType(typeof(FeatureOverride))!;

        entity.GetIndexes().Should().Contain(index =>
            index.Properties.Count == 1 && index.Properties[0].Name == nameof(FeatureOverride.UserId));
    }

    [Fact(DisplayName = "OrganizationUser: one membership per user and organization, with what the access checks read")]
    public void OrganizationUser_membership_is_unique_and_covering()
    {
        IEntityType entity = Model().FindEntityType(typeof(OrganizationUser))!;

        IIndex membership = entity.GetIndexes().Single(index =>
            index.Properties.Select(property => property.Name).SequenceEqual([nameof(OrganizationUser.UserId), nameof(OrganizationUser.OrganizationId)]));

        membership.IsUnique.Should().BeTrue();
        membership.GetFilter().Should().BeNull();
        membership.GetIncludeProperties().Should().BeEquivalentTo(
            nameof(OrganizationUser.Status), nameof(OrganizationUser.IsDeleted), nameof(OrganizationUser.IsAdmin));
    }

    [Fact(DisplayName = "Every enum stored by name has a bounded column that holds its longest name")]
    public void Enum_columns_are_bounded()
    {
        IProperty[] enumColumns = Model().GetEntityTypes()
            .SelectMany(entity => entity.GetProperties())
            .Where(property => property.ClrType.IsEnum && property.GetProviderClrType() == typeof(string))
            .ToArray();

        enumColumns.Should().NotBeEmpty();

        foreach (IProperty column in enumColumns)
        {
            int longestName = Enum.GetNames(column.ClrType).Max(name => name.Length);

            column.GetMaxLength().Should().NotBeNull(because: $"{column.DeclaringType.DisplayName()}.{column.Name} would otherwise be nvarchar(max)");
            column.GetMaxLength().Should().BeGreaterThanOrEqualTo(longestName, because: $"{column.DeclaringType.DisplayName()}.{column.Name} must hold every {column.ClrType.Name}");
        }
    }
}
