using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace VerticalSlice.Api;

public sealed class ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        IDateTimeService dateTimeService,
        IEventPublisher publisher,
        ICurrentUserService currentUserService
    ) : DbContext(options), IApplicationDbContext
{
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
        foreach (var entity in entities)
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
        foreach (var entry in ChangeTracker.Entries<IBaseEntity>())
        {
            var changeUserId = GetCurrentUserIdSafely();

            switch (entry.State)
            {
                case EntityState.Added:
                    SetEntityProperty(entry.Entity, "CreatedOn", dateTimeService.UtcNow);
                    SetEntityProperty(entry.Entity, "CreatedByID", changeUserId);
                    break;
                case EntityState.Deleted:
                    SetEntityProperty(entry.Entity, "DeletedOn", dateTimeService.UtcNow);
                    SetEntityProperty(entry.Entity, "DeletedByID", changeUserId);
                    SetEntityProperty(entry.Entity, "IsDeleted", true);
                    entry.State = EntityState.Modified;
                    break;
                case EntityState.Modified:
                    SetEntityProperty(entry.Entity, "LastUpdatedOn", dateTimeService.UtcNow);
                    SetEntityProperty(entry.Entity, "LastUpdatedByID", changeUserId);
                    break;
            }
        }

        await base.SaveChangesAsync(cancellationToken);

        #region Publish Domain Events

        var domainEventEntities = ChangeTracker
            .Entries<IHasDomainEvent>()
            .Select(e => e.Entity)
            .ToList();

        var notifications = domainEventEntities
            .SelectMany(e => e.Events)
            .ToList();

        foreach (var entity in domainEventEntities)
        {
            entity.ClearDomainEvents();
        }

        foreach (var notification in notifications)
        {
            await publisher.Publish(notification, cancellationToken);
        }

        #endregion
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Conventions.Add(_ => new StrongIdConvention());
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyGeneratedEntityConfigurations();

        base.OnModelCreating(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.ClrType.GetProperties())
            {
                if (property.PropertyType.IsEnum)
                {
                    modelBuilder
                        .Entity(entityType.Name)
                        .Property(property.Name)
                        .HasConversion<string>();
                }
            }

            if (typeof(IHasDomainEvent).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .Ignore(nameof(IHasDomainEvent.Events));
            }

            if (!typeof(IBaseEntity).IsAssignableFrom(entityType.ClrType))
            {
                continue;
            }

            // Skip owned entity types - they are managed by their owner
            if (entityType.IsOwned())
            {
                continue;
            }

            // Check if entity has IsDeleted property before applying soft delete filter
            var isDeletedProperty = entityType.ClrType.GetProperty("IsDeleted");
            if (isDeletedProperty != null && isDeletedProperty.PropertyType == typeof(bool))
            {
                // Only apply global query filter to root entity types (not derived types in inheritance hierarchy)
                if (entityType.BaseType == null)
                {
                    var method = SetGlobalQueryForIsDeletedMethod?.MakeGenericMethod(entityType.ClrType);
                    method?.Invoke(this, [modelBuilder]);
                }
            }
        }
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
        var propertyInfo = entity.GetType().GetProperty(propertyName);
        if (propertyInfo != null && propertyInfo.CanWrite)
        {
            propertyInfo.SetValue(entity, value);
        }
    }

    private static readonly MethodInfo? SetGlobalQueryForIsDeletedMethod = typeof(ApplicationDbContext)
        .GetMethod(nameof(SetGlobalQueryForIsDeleted), BindingFlags.NonPublic | BindingFlags.Instance);

    private void SetGlobalQueryForIsDeleted<T>(ModelBuilder builder) where T : class, IBaseEntity
    {
        builder.Entity<T>().HasQueryFilter(entity => !EF.Property<bool>(entity, "IsDeleted"));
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
        var entityType = entityTypeBuilder.Metadata;
        
        foreach (var clrProp in entityType.ClrType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var (isStrongId, strongIdType, isNullable) = TryGetStrongIdType(clrProp.PropertyType);
            
            if (!isStrongId || strongIdType == null)
                continue;

            var propertyBuilder = entityTypeBuilder.Property(clrProp);
            if (propertyBuilder is null) continue;

            // Create the appropriate converter based on nullability
            ValueConverter converter;
            if (isNullable)
            {
                var converterType = typeof(NullableStrongIdValueConverter<>).MakeGenericType(strongIdType);
                converter = (ValueConverter)Activator.CreateInstance(converterType)!;
            }
            else
            {
                var converterType = typeof(StrongIdValueConverter<>).MakeGenericType(strongIdType);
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
        var underlyingType = Nullable.GetUnderlyingType(propertyType);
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
        var value = Expression.Parameter(typeof(int));
        var id = Expression.New(typeof(Id).GetConstructor([typeof(int)])!, value);
        var strongId = Expression.New(typeof(TStrongId).GetConstructor([typeof(Id)])!, id);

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
