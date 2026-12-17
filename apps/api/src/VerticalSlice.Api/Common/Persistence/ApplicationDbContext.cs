using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.EntityFrameworkCore.ChangeTracking;
#if (UsePostgres)
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
#endif

namespace VerticalSlice.Api;

/// <summary>The EF Core context behind <see cref="IApplicationDbContext"/>, which features inject instead.</summary>
/// <param name="options">The options for this context.</param>
/// <param name="dateTimeService">The clock for the audit fields.</param>
/// <param name="publisher">The publisher for the events entities raise.</param>
/// <param name="currentUserService">The user for the audit fields and the tenant filter.</param>
/// <remarks>
/// Each save also sets the audit fields, increments versions, turns deletes into soft deletes and publishes events.
/// </remarks>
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

    /// <inheritdoc/>
    public IQueryable<T> GetQueryable<T>() where T : class, IBaseEntity
    {
        return Set<T>().AsQueryable();
    }

    /// <inheritdoc/>
    public new void Add<T>(T entity) where T : IBaseEntity
    {
        base.Add(entity);
    }

    /// <inheritdoc/>
    public new void Update<T>(T entity) where T : IBaseEntity
    {
        base.Update(entity);
    }

    /// <inheritdoc/>
    public void Delete<T>(T entity) where T : IBaseEntity
    {
        Remove(entity);
    }

    /// <inheritdoc/>
    public void AddRange<T>(IEnumerable<T> entities) where T : IBaseEntity
    {
        foreach (T entity in entities)
        {
            base.Add(entity);
        }
    }

    /// <inheritdoc/>
    public void RemoveRange<T>(IEnumerable<T> entities) where T : IBaseEntity
    {
        // One at a time, as AddRange: T isn't a class, so base.RemoveRange(entities) would bind to its params object[]
        // and take the whole collection for a single entity.
        foreach (T entity in entities)
        {
            base.Remove(entity);
        }
    }

    /// <inheritdoc/>
    public void RemoveRange<T>(params T[] entities) where T : IBaseEntity
    {
        RemoveRange((IEnumerable<T>)entities);
    }

    /// <inheritdoc/>
    public new async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Changes are detected once, here. Every write below goes through the change tracker, which records it as it's
        // made, so the scans that Entries() and base.SaveChangesAsync() would each run again are turned off until the
        // events are collected.
        bool autoDetectChanges = ChangeTracker.AutoDetectChangesEnabled;

        if (autoDetectChanges)
            ChangeTracker.DetectChanges();

        List<INotification> notifications;
        ChangeTracker.AutoDetectChangesEnabled = false;

        try
        {
            StampChanges();

            await AdvanceFeatureConfigurationVersionAsync(cancellationToken);

            await base.SaveChangesAsync(cancellationToken);

            notifications = TakeDomainEvents();
        }
        finally
        {
            ChangeTracker.AutoDetectChangesEnabled = autoDetectChanges;
        }

        foreach (INotification notification in notifications)
        {
            await publisher.Publish(notification, cancellationToken);
        }
    }

    /// <summary>Moves versions on and fills in the audit fields of every row being added, changed or deleted.</summary>
    private void StampChanges()
    {
        // Read once a save, and only when a row needs them.
        ApplicationUserId? changeUserId = null;
        DateTime now = default;
        bool stamped = false;

        foreach (EntityEntry<IBaseEntity> entry in ChangeTracker.Entries<IBaseEntity>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            if (!stamped)
            {
                changeUserId = GetCurrentUserIdSafely();
                now = dateTimeService.UtcNow;
                stamped = true;
            }

            // Every save of a versioned row moves its version on, soft deletes included. The version is also the row's
            // concurrency token, so a save based on a stale read fails rather than overwriting someone else's change.
            if (entry.Entity is IVersioned)
            {
                PropertyEntry version = entry.Property(nameof(IVersioned.Version));
                version.CurrentValue = entry.State == EntityState.Added ? 1L : (long)version.OriginalValue! + 1;
            }

            switch (entry.State)
            {
                case EntityState.Added:
                    SetProperty(entry, nameof(IAuditableEntity<>.CreatedOn), now);
                    SetProperty(entry, nameof(IAuditableEntity<>.CreatedById), changeUserId);
                    break;
                case EntityState.Deleted:
                    SetProperty(entry, nameof(IAuditableEntity<>.DeletedOn), now);
                    SetProperty(entry, nameof(IAuditableEntity<>.DeletedById), changeUserId);
                    SetProperty(entry, nameof(IAuditableEntity<>.IsDeleted), true);
                    entry.State = EntityState.Modified;
                    break;
                case EntityState.Modified:
                    SetProperty(entry, nameof(IAuditableEntity<>.LastUpdatedOn), now);
                    SetProperty(entry, nameof(IAuditableEntity<>.LastUpdatedById), changeUserId);
                    break;
            }
        }
    }

    /// <summary>
    /// Gives <see cref="FeatureConfigurationVersion"/> a new token when this save changes a feature or an override, so the
    /// version commits in the same transaction as the change: every server's next poll sees it, whoever forgets what.
    /// </summary>
    private async Task AdvanceFeatureConfigurationVersionAsync(CancellationToken cancellationToken)
    {
        bool changesFeatures = ChangeTracker
            .Entries<IFeatureConfiguration>()
            .Any(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

        if (!changesFeatures)
            return;

        FeatureConfigurationVersion[] rows = await Set<FeatureConfigurationVersion>()
            .Where(version => version.Id == FeatureConfigurationVersion.SingletonId)
            .ToArrayAsync(cancellationToken);

        // Migrations seed the row; only a fresh in-memory database is without it.
        if (rows.Length == 0)
        {
            base.Add(FeatureConfigurationVersion.Create());
            return;
        }

        // Through the change tracker, which marks the column changed: change detection is off during the save.
        Entry(rows[0]).Property(version => version.Token).CurrentValue = Guid.NewGuid();
    }

    /// <summary>The events raised by saved rows, each row's cleared so it's published once.</summary>
    private List<INotification> TakeDomainEvents()
    {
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

        return notifications;
    }

    /// <summary>The longest enum member name a column stored by name can hold.</summary>
    public const int EnumMaxLength = 32;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Conventions.Add(_ => new StrongIdConvention());
        RefinedTypeStorage.Configure(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
#if (UsePostgres)

        // Times are stored as UTC without an offset, as SQL Server's datetime2 stores them. Npgsql's default,
        // timestamp with time zone, refuses a DateTime whose Kind isn't Utc.
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp without time zone");
#endif
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyGeneratedEntityConfigurations();

        base.OnModelCreating(modelBuilder);

        foreach (IMutableEntityType entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (PropertyInfo property in entityType.ClrType.GetProperties())
            {
                // Stored by name, which fits in 32: unbounded, the column would be the database's longest text type.
                // A length the entity's configuration sets itself is kept.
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

    // Through the change tracker, not reflection: it marks the column changed without another DetectChanges, and sets
    // init-only properties. An entity without the property, one that isn't auditable, is left alone.
    private static void SetProperty(EntityEntry entry, string propertyName, object? value)
    {
        if (entry.Metadata.FindProperty(propertyName) is IProperty property)
            entry.Property(property).CurrentValue = value;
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
#if (UseSqlServer)
                propertyBuilder.HasAnnotation(
                    "SqlServer:ValueGenerationStrategy",
                    SqlServerValueGenerationStrategy.IdentityColumn);
#elif (UsePostgres)
                propertyBuilder.HasAnnotation(
                    "Npgsql:ValueGenerationStrategy",
                    NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);
#elif (UseSqlite)
                // Set explicitly: EF's convention leaves it off a key with a value converter.
                propertyBuilder.HasAnnotation("Sqlite:Autoincrement", true);
#endif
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

#region RefinedTypeConversion

// Stores every [Text] and [Number] type as its value, and a [Text] type in a column of its maximum length. The
// configuration covers nullable properties of the type too.
file static class RefinedTypeStorage
{
    public static void Configure(ModelConfigurationBuilder configurationBuilder)
    {
        foreach (Type type in typeof(ApplicationDbContext).Assembly.GetTypes())
        {
            if (!type.IsValueType)
                continue;

            if (Implements(type, typeof(IRefinedText<>)))
            {
                PropertiesConfigurationBuilder properties = configurationBuilder
                    .Properties(type)
                    .HaveConversion(typeof(RefinedTextConverter<>).MakeGenericType(type));

                if (type.GetCustomAttribute<TextAttribute>() is { MaxLength: < int.MaxValue } text)
                    properties.HaveMaxLength(text.MaxLength);
            }
            else if (Implements(type, typeof(IRefinedNumber<>)))
            {
                configurationBuilder
                    .Properties(type)
                    .HaveConversion(typeof(RefinedNumberConverter<>).MakeGenericType(type));
            }
        }
    }

    private static bool Implements(Type type, Type openInterface) =>
        type.GetInterfaces().Any(implemented =>
            implemented.IsGenericType
            && implemented.GetGenericTypeDefinition() == openInterface
            && implemented.GetGenericArguments()[0] == type);

    // A stored value always met the type's rules when it was saved, so one that doesn't is a corrupt row, not a request
    // error: it fails loudly rather than reading as the type's default.
    public static TText ReadText<TText>(string stored) where TText : struct, IRefinedText<TText> =>
        TText.TryFrom(stored, out TText value)
            ? value
            : throw new InvalidOperationException($"A stored {typeof(TText).Name} breaks the type's rules: \"{stored}\".");

    public static TNumber ReadNumber<TNumber>(long stored) where TNumber : struct, IRefinedNumber<TNumber> =>
        TNumber.TryFrom(stored, out TNumber value)
            ? value
            : throw new InvalidOperationException($"A stored {typeof(TNumber).Name} is out of the type's range: {stored}.");
}

file sealed class RefinedTextConverter<TText>() : ValueConverter<TText, string>(
    value => value.Value,
    stored => RefinedTypeStorage.ReadText<TText>(stored))
    where TText : struct, IRefinedText<TText>;

file sealed class RefinedNumberConverter<TNumber>() : ValueConverter<TNumber, long>(
    value => value.Value,
    stored => RefinedTypeStorage.ReadNumber<TNumber>(stored))
    where TNumber : struct, IRefinedNumber<TNumber>;

#endregion
