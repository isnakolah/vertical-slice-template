using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace VerticalSlice.Api;

public sealed class ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        IDateTimeService dateTimeService,
        IEventPublisher publisher,
        ICurrentUserService currentUserService
    ) : DbContext(options), IApplicationDbContext
{
    /// <summary>
    /// The signed-in user, read by the <see cref="QueryFilters.Tenant"/> filter each time it runs. Throws when
    /// there's no signed-in user, so a query that forgets about tenants fails instead of returning nothing.
    /// </summary>
    internal ApplicationUserId TenantUserId =>
        currentUserService.UserId is { HasValue: true } userId
            ? userId
            : throw new InvalidOperationException(
                "This query is scoped to the signed-in user's organizations, but no user is signed in. " +
                "If it's meant to read across organizations, as sign-in does, add .IgnoreQueryFilters([QueryFilters.Tenant]).");

    public IQueryable<T> GetQueryable<T>() where T : class, IBaseEntity
    {
        return Set<T>().AsQueryable();
    }

    public new void Add<T>(T entity) where T : IBaseEntity
    {
        base.Add(entity);
    }

    public new void Update<T>(T entity) where T : IBaseEntity
    {
        base.Update(entity);
    }

    public void Delete<T>(T entity) where T : IBaseEntity
    {
        Remove(entity);
    }

    public void AddRange<T>(IEnumerable<T> entities) where T : IBaseEntity
    {
        foreach (T entity in entities)
        {
            base.Add(entity);
        }
    }

    public void RemoveRange<T>(IEnumerable<T> entities) where T : IBaseEntity
    {
        base.RemoveRange(entities);
    }

    public void RemoveRange<T>(params T[] entities) where T : IBaseEntity
    {
        base.RemoveRange(entities);
    }

    public new async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (EntityEntry<IBaseEntity> entry in ChangeTracker.Entries<IBaseEntity>())
        {
            ApplicationUserId? changeUserId = GetCurrentUserIdSafely();

            // Every save of a versioned row moves its version on, soft deletes included. The version is also the row's
            // concurrency token, so a save based on a stale read fails rather than overwriting someone else's change.
            if (entry.Entity is IVersioned && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                PropertyEntry version = entry.Property(nameof(IVersioned.Version));
                version.CurrentValue = entry.State == EntityState.Added ? 1L : (long)version.OriginalValue! + 1;
            }

            switch (entry.State)
            {
                case EntityState.Added:
                    SetEntityProperty(entry.Entity, "CreatedOn", dateTimeService.UtcNow);
                    SetEntityProperty(entry.Entity, "CreatedById", changeUserId);
                    break;
                case EntityState.Deleted:
                    SetEntityProperty(entry.Entity, "DeletedOn", dateTimeService.UtcNow);
                    SetEntityProperty(entry.Entity, "DeletedById", changeUserId);
                    SetEntityProperty(entry.Entity, "IsDeleted", true);
                    entry.State = EntityState.Modified;
                    break;
                case EntityState.Modified:
                    SetEntityProperty(entry.Entity, "LastUpdatedOn", dateTimeService.UtcNow);
                    SetEntityProperty(entry.Entity, "LastUpdatedById", changeUserId);
                    break;
            }
        }

        await base.SaveChangesAsync(cancellationToken);

        #region Publish Domain Events

        List<IHasDomainEvent> domainEventEntities = ChangeTracker
            .Entries<IHasDomainEvent>()
            .Select(e => e.Entity)
            .ToList();

        List<INotification> notifications = domainEventEntities
            .SelectMany(e => e.Events)
            .ToList();

        foreach (IHasDomainEvent entity in domainEventEntities)
        {
            entity.ClearDomainEvents();
        }

        foreach (INotification notification in notifications)
        {
            await publisher.Publish(notification, cancellationToken);
        }

        #endregion
    }

    /// <summary>The longest enum member name a column stored by name can hold.</summary>
    public const int EnumMaxLength = 32;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Conventions.Add(_ => new StrongIdConvention());
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyGeneratedEntityConfigurations();

        base.OnModelCreating(modelBuilder);

        foreach (IMutableEntityType entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (PropertyInfo property in entityType.ClrType.GetProperties())
            {
                // Stored by name, which fits in 32: unbounded, the column is nvarchar(max), or nvarchar(450) once
                // indexed. A length the entity's configuration sets itself is kept.
                if (property.PropertyType.IsEnum)
                {
                    PropertyBuilder enumProperty = modelBuilder
                        .Entity(entityType.Name)
                        .Property(property.Name)
                        .HasConversion<string>();

                    if (enumProperty.Metadata.GetMaxLength() is null)
                        enumProperty.HasMaxLength(EnumMaxLength);
                }
            }

            if (typeof(IVersioned).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .Property(nameof(IVersioned.Version))
                    .IsConcurrencyToken();
            }

            if (typeof(IHasDomainEvent).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .Ignore(nameof(IHasDomainEvent.Events));
            }
        }

        // Named, so a query can turn one off on its own. Each is defined in Common/Persistence/QueryFilters.
        modelBuilder.ApplySoftDeleteFilter();
        modelBuilder.ApplyTenantFilter(this);
    }
    
    private ApplicationUserId? GetCurrentUserIdSafely()
    {
        try
        {
            return currentUserService.UserId;
        }
        catch
        {
            return null;
        }
    }

    private static void SetEntityProperty<T>(T entity, string propertyName, object? value) where T : class
    {
        PropertyInfo? propertyInfo = entity.GetType().GetProperty(propertyName);
        if (propertyInfo != null && propertyInfo.CanWrite)
        {
            propertyInfo.SetValue(entity, value);
        }
    }
}
    
#region IdConversion

// Convention: for any entity property whose type implements IStronglyTypedId, configure value conversion and generation
file sealed class StrongIdConvention : IEntityTypeAddedConvention
{
    public void ProcessEntityTypeAdded(
        IConventionEntityTypeBuilder entityTypeBuilder,
        IConventionContext<IConventionEntityTypeBuilder> context)
    {
        IConventionEntityType entityType = entityTypeBuilder.Metadata;
        
        foreach (PropertyInfo clrProp in entityType.ClrType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            (bool isStrongId, Type? strongIdType, bool isNullable) = TryGetStrongIdType(clrProp.PropertyType);
            
            if (!isStrongId || strongIdType == null)
                continue;

            IConventionPropertyBuilder? propertyBuilder = entityTypeBuilder.Property(clrProp);
            if (propertyBuilder is null) continue;

            // Create the appropriate converter based on nullability
            ValueConverter converter;
            if (isNullable)
            {
                Type converterType = typeof(NullableStrongIdValueConverter<>).MakeGenericType(strongIdType);
                converter = (ValueConverter)Activator.CreateInstance(converterType)!;
            }
            else
            {
                Type converterType = typeof(StrongIdValueConverter<>).MakeGenericType(strongIdType);
                converter = (ValueConverter)Activator.CreateInstance(converterType)!;
            }
            
            propertyBuilder.HasConversion(converter);

            // If it's the Id/ID property, configure value generation on add
            if (string.Equals(clrProp.Name, "Id", StringComparison.Ordinal) ||
                string.Equals(clrProp.Name, "ID", StringComparison.Ordinal))
            {
                propertyBuilder.ValueGenerated(ValueGenerated.OnAdd);
                propertyBuilder.HasAnnotation(
                    "SqlServer:ValueGenerationStrategy",
                    SqlServerValueGenerationStrategy.IdentityColumn);
            }
        }
    }
    
    private static (bool isStrongId, Type? strongIdType, bool isNullable) TryGetStrongIdType(Type propertyType)
    {
        // Check if it's a nullable type
        Type? underlyingType = Nullable.GetUnderlyingType(propertyType);
        if (underlyingType != null)
        {
            // It's nullable - check if the underlying type is a strongly typed ID
            if (typeof(IStronglyTypedId).IsAssignableFrom(underlyingType))
            {
                return (true, underlyingType, true);
            }
        }
        else
        {
            // It's not nullable - check if it's a strongly typed ID
            if (typeof(IStronglyTypedId).IsAssignableFrom(propertyType))
            {
                return (true, propertyType, false);
            }
        }
        
        return (false, null, false);
    }
}

// Builds a strong ID from a database value, or from the negative temporary key EF gives a new row.
// It skips ID's implicit conversion from int, which turns anything below 1 into default: every new
// row would then share one key, and adding two to a context would throw.
[SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
file static class StrongIdFactory<TStrongId>
    where TStrongId : struct, IStronglyTypedId
{
    public static readonly Func<int, TStrongId> Create = Build();

    private static Func<int, TStrongId> Build()
    {
        ParameterExpression value = Expression.Parameter(typeof(int));
        NewExpression id = Expression.New(typeof(Id).GetConstructor([typeof(int)])!, value);
        NewExpression strongId = Expression.New(typeof(TStrongId).GetConstructor([typeof(Id)])!, id);

        return Expression.Lambda<Func<int, TStrongId>>(strongId, value).Compile();
    }
}

// Generic converter for strongly typed IDs (non-nullable)
[SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
file sealed class StrongIdValueConverter<TStrongId> : ValueConverter<TStrongId, int>
    where TStrongId : struct, IStronglyTypedId
{
    public StrongIdValueConverter() : base(
        v => v.Value,
        v => StrongIdFactory<TStrongId>.Create(v))
    { }
}

// Generic converter for nullable strongly typed IDs
[SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
file sealed class NullableStrongIdValueConverter<TStrongId> : ValueConverter<TStrongId?, int?>
    where TStrongId : struct, IStronglyTypedId
{
    public NullableStrongIdValueConverter() : base(
        v => v.HasValue ? v.Value.Value : null,
        v => v.HasValue ? StrongIdFactory<TStrongId>.Create(v.Value) : null)
    { }
}

#endregion
