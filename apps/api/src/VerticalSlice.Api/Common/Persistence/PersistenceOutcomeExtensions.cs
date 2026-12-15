using System.Linq.Expressions;
using System.Data.Common;
using System.Diagnostics;
using EntityFramework.Exceptions.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace VerticalSlice.Api;

/// <summary>
/// The ways a lookup or a save says "that didn't work" (no row, an exception from <c>SaveChangesAsync</c>) turned into
/// error values, so a handler never checks for null or catches:
/// <code>
/// (Todo todo, TodoErrors.NotFound? error) = await dbContext.GetQueryable&lt;Todo&gt;()
///     .FirstOrErrorAsync(predicate: existing => existing.Id == request.Id, onMissing: () => new TodoErrors.NotFound(request.Id), cancellationToken: cancellationToken);
///
/// if (error is TodoErrors.NotFound)
///     return error;
/// </code>
/// <c>FirstOrDefault</c>, <c>SingleOrDefault</c>, <c>Find</c> and the like aren't used in feature code (ET0010): a
/// missing row is an error the caller names and checks, never a <see langword="null"/> or a <see langword="default"/>.
/// The save's errors are <see cref="PersistenceErrors"/>; see there for passing them on.
/// </summary>
public static class PersistenceOutcomeExtensions
{
    extension<T>(IQueryable<T> source)
        where T : notnull
    {
        /// <summary>Returns the first row that satisfies a condition, or an error if there's none.</summary>
        /// <param name="predicate">A function to test each row for a condition. It's translated to SQL.</param>
        /// <param name="onMissing">A function to create the error, such as <c>() => new TodoErrors.NotFound(request.Id)</c>.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        public async Task<Outcome<T, TError>> FirstOrErrorAsync<TError>(
            Expression<Func<T, bool>> predicate,
            Func<TError> onMissing,
            CancellationToken cancellationToken)
            where TError : Error
        {
            ArgumentNullException.ThrowIfNull(onMissing);

            // One row at most, and no null to stand for "none": the list is empty instead.
            List<T> found = await source.Where(predicate).Take(1).ToListAsync(cancellationToken);

            return found is [T first] ? first : onMissing();
        }

        /// <summary>Returns the first row of the query, or an error if there's none.</summary>
        /// <param name="onMissing">A function to create the error, such as <c>() => new TodoErrors.NotFound(request.Id)</c>.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        public async Task<Outcome<T, TError>> FirstOrErrorAsync<TError>(
            Func<TError> onMissing,
            CancellationToken cancellationToken)
            where TError : Error
        {
            ArgumentNullException.ThrowIfNull(onMissing);

            List<T> found = await source.Take(1).ToListAsync(cancellationToken);

            return found is [T first] ? first : onMissing();
        }

        /// <summary>Not for queries: it would read every row into memory to test them there. Use <c>FirstOrErrorAsync</c>.</summary>
        /// <param name="predicate">Pass it to <c>FirstOrErrorAsync</c> instead, where it runs in SQL.</param>
        /// <param name="onMissing">Pass it to <c>FirstOrErrorAsync</c> instead.</param>
        [Obsolete("FirstOrError tests rows in memory. Use FirstOrErrorAsync, which runs in SQL.", error: true)]
        public Outcome<T, TError> FirstOrError<TError>(Func<T, bool> predicate, Func<TError> onMissing)
            where TError : Error =>
            // Unreachable: the attribute makes every call a compile error.
            throw new UnreachableException("Use FirstOrErrorAsync.");
    }

    extension<T>(IEnumerable<T> source)
        where T : notnull
    {
        /// <summary>Returns the first item of a loaded collection that satisfies a condition, or an error if there's none.</summary>
        /// <param name="predicate">A function to test each item for a condition.</param>
        /// <param name="onMissing">A function to create the error.</param>
        public Outcome<T, TError> FirstOrError<TError>(Func<T, bool> predicate, Func<TError> onMissing)
            where TError : Error
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(predicate);
            ArgumentNullException.ThrowIfNull(onMissing);

            foreach (T item in source)
            {
                if (predicate(item))
                    return item;
            }

            return onMissing();
        }
    }

    extension(IApplicationDbContext dbContext)
    {
        /// <summary>
        /// Saves, and returns <see langword="null"/>, or the database's refusal as a value: a unique index
        /// (<see cref="PersistenceErrors.Duplicate"/>), a foreign key (<see cref="PersistenceErrors.ReferenceMissing"/>)
        /// a row changed or deleted since it was read (<see cref="PersistenceErrors.Changed"/>), or anything else the
        /// database refuses (<see cref="PersistenceErrors.SaveFailed"/>, a 500 with a general message). A save has no
        /// value to return, so like Go's <c>err</c> the result is the error alone.
        /// </summary>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [ErrorAdapter]
        public async Task<SaveErrors?> SaveChangesOrErrorAsync(
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(dbContext);

            // The database's error codes become these exceptions through EntityFramework.Exceptions (UseExceptionProcessor).
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);

                return null;
            }
            catch (UniqueConstraintException exception)
            {
#if (UseSqlite)
                return new PersistenceErrors.Duplicate(ReportedProperties(exception.ConstraintProperties is { Count: > 0 } properties
                    ? properties
                    : SqliteConstraintColumns(exception.InnerException?.Message)));
#else
                return new PersistenceErrors.Duplicate(ReportedProperties(exception.ConstraintProperties));
#endif
            }
            catch (ReferenceConstraintException exception)
            {
                return new PersistenceErrors.ReferenceMissing(exception.ConstraintProperties ?? []);
            }
            catch (DbUpdateConcurrencyException)
            {
                return new PersistenceErrors.Changed();
            }
            catch (Exception exception) when (exception is DbUpdateException or DbException or RetryLimitExceededException)
            {
                // Recorded on the request's trace; the error's message to the client stays general.
                Activity.Current?.AddException(exception);

                return new PersistenceErrors.SaveFailed(exception);
            }
        }
    }

    /// <summary>
    /// The properties a unique index covers, as a client knows them. A <c>Normalized&lt;Name&gt;</c> property (such as
    /// <see cref="Features.UserManagement.Entities.ApplicationUser.NormalizedEmail"/>) is a column for comparing, never
    /// sent, so a clash on it is reported against <c>&lt;Name&gt;</c>, the field the client sent.
    /// </summary>
    /// <param name="properties">The entity's property names; null returns an empty list.</param>
    public static IReadOnlyList<string> ReportedProperties(IReadOnlyList<string>? properties) =>
        properties is null
            ? []
            : [.. properties.Select(property =>
                property.StartsWith("Normalized", StringComparison.Ordinal) && property.Length > "Normalized".Length
                    ? property["Normalized".Length..]
                    : property)];
#if (UseSqlite)

    /// <summary>
    /// The columns SQLite names when it refuses a row, such as <c>NormalizedEmail</c> in "UNIQUE constraint failed:
    /// ApplicationUser.NormalizedEmail". SQLite names no index, so EntityFramework.Exceptions can't tell the properties
    /// itself. Each column is named for its property.
    /// </summary>
    /// <param name="message">SQLite's error message; null returns an empty list.</param>
    public static IReadOnlyList<string> SqliteConstraintColumns(string? message) =>
        message is null || System.Text.RegularExpressions.Regex.Match(message, "constraint failed: (?<columns>[^']+)") is not { Success: true } match
            ? []
            : [.. match.Groups["columns"].Value.Split(", ").Select(column => column[(column.IndexOf('.') + 1)..])];
#endif
}
