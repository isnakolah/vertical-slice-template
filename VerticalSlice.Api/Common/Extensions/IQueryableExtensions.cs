using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

public static class IQueryableExtensions
{
    private const int DefaultPageSize = 10;
    private const int MaxPageSize = 100;

    public static IQueryable<T> ConditionalWhere<T>(this IQueryable<T> query, bool condition, Expression<Func<T, bool>> predicate)
    {
        return condition
            ? query.Where(predicate)
            : query;
    }

    public static int ClampPageSize(int? pageSize)
    {
        return Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
    }

    /// <summary>
    /// Orders by the sort key, with the ID breaking ties, and returns the page after <paramref name="lastId"/>.
    /// The cursor stays a plain ID: this looks up that row's sort key, then seeks past it, so the cost
    /// doesn't grow with how far through the list the caller is.
    /// </summary>
    public static async Task<IQueryable<T>> PageAsync<T, TKey, TId>(
        this IQueryable<T> query,
        Expression<Func<T, TKey>> sortKey,
        bool descending,
        Expression<Func<T, TId>> idSelector,
        TId? lastId,
        int? pageSize,
        CancellationToken cancellationToken)
        where T : class
        where TId : struct, IStronglyTypedId
    {
        var size = ClampPageSize(pageSize);

        var ordered = descending
            ? query.OrderByDescending(sortKey).ThenByDescending(idSelector)
            : query.OrderBy(sortKey).ThenBy(idSelector);

        if (lastId is not { HasValue: true } last)
        {
            return ordered.Take(size);
        }

        var parameter = Expression.Parameter(typeof(T), "row");
        var id = Replace(idSelector, parameter);
        var lastIdValue = Parameterized(last);

        // Soft delete is turned off so a row deleted between pages still works as a cursor. Every other filter
        // still applies, the tenant filter and the caller's own, so a cursor from another organization finds nothing.
        var lastKeys = await query
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Where(Expression.Lambda<Func<T, bool>>(Expression.Equal(id, lastIdValue), parameter))
            .Select(sortKey)
            .Take(1)
            .ToListAsync(cancellationToken);

        if (lastKeys.Count == 0)
        {
            return ordered.Take(0);
        }

        var key = Replace(sortKey, parameter);
        var lastKeyValue = Parameterized(lastKeys[0]);

        var after = Expression.OrElse(
            IsAfter(key, lastKeyValue, descending),
            Expression.AndAlso(
                Expression.Equal(key, lastKeyValue),
                descending ? Expression.LessThan(id, lastIdValue) : Expression.GreaterThan(id, lastIdValue)));

        return ordered
            .Where(Expression.Lambda<Func<T, bool>>(after, parameter))
            .Take(size);
    }

    private static Expression IsAfter(Expression key, Expression lastKey, bool descending)
    {
        // Strings have no > operator in C#, but EF translates a string.Compare result to one in SQL.
        if (key.Type == typeof(string))
        {
            var compare = typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!;

            key = Expression.Call(compare, key, lastKey);
            lastKey = Expression.Constant(0);
        }

        return descending
            ? Expression.LessThan(key, lastKey)
            : Expression.GreaterThan(key, lastKey);
    }

    private static Expression Replace<T, TResult>(Expression<Func<T, TResult>> selector, ParameterExpression parameter)
    {
        return new ParameterReplacer(selector.Parameters[0], parameter).Visit(selector.Body);
    }

    // A field on a closure makes EF send a SQL parameter, where a constant would be inlined into the
    // SQL text and give every cursor its own cached plan.
    private static MemberExpression Parameterized<TValue>(TValue value)
    {
        return Expression.Field(Expression.Constant(new StrongBox<TValue>(value)), nameof(StrongBox<TValue>.Value));
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            return node == from ? to : node;
        }
    }
}
