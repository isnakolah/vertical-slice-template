#if (UseSqlite)
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
#endif

namespace VerticalSlice.Api;

/// <summary>The database this app was made for, chosen with <c>dotnet new vertical-slice --database</c>.</summary>
public static class DatabaseProvider
{
#if (UseSqlServer)
    public const string Name = "sqlserver";
#elif (UsePostgres)
    public const string Name = "postgres";
#elif (UseSqlite)
    public const string Name = "sqlite";
#endif
}
#if (UseSqlite)

/// <summary>
/// The entity configurations' SQL Server and PostgreSQL calls, as SQLite has them. An identity column is an
/// <c>INTEGER PRIMARY KEY AUTOINCREMENT</c>, which never hands out a deleted row's ID again; and an index holds only its
/// keys, so there are no included columns.
/// </summary>
public static class SqliteModelBuilderExtensions
{
    extension<TProperty>(PropertyBuilder<TProperty> property)
    {
        public PropertyBuilder<TProperty> UseIdentityColumn() => property.UseAutoincrement();
    }

    extension<TEntity>(IndexBuilder<TEntity> index)
    {
        public IndexBuilder<TEntity> IncludeProperties(Expression<Func<TEntity, object?>> includeExpression) => index;
    }
}
#endif
