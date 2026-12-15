using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

/// <summary>What a list query needs: optional filters (<c>ConditionalWhere</c>) and paging (<c>PageAsync</c>).</summary>
public static class IQueryableExtensions
{
    extension<T>(IQueryable<T> query)
    {
        /// <summary>Filters the query if a condition is true, for a list's optional filters.</summary>
        /// <param name="condition"><see langword="true"/> to apply the filter; otherwise, <see langword="false"/>.</param>
        /// <param name="predicate">A function to test each row for a condition. It's translated to SQL.</param>
        /// <example>
        /// <code>
        /// .ConditionalWhere(
        ///     condition: request.Completed.HasValue,
        ///     predicate: todo => todo.IsCompleted == request.Completed)
        /// </code>
        /// </example>
        public IQueryable<T> ConditionalWhere(bool condition, Expression<Func<T, bool>> predicate)
        {
            return condition
                ? query.Where(predicate)
                : query;
        }
    }

    extension<T>(IQueryable<T> query)
        where T : class
    {
        /// <summary>Orders the query by the request's sort and selects the page its cursor points to.</summary>
        /// <param name="request">The list request.</param>
        /// <param name="cursors">The codec that reads and writes cursors.</param>
        /// <param name="idSelector">A function to select the row's ID, which breaks ties.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <returns>The page, or <see cref="PagingErrors.InvalidCursor"/> if the cursor is for another sort or other filters.</returns>
        /// <remarks>Filter the query before calling this, and project the page's rows after.</remarks>
        public Task<Outcome<PageQuery<T>, PagingErrors.InvalidCursor>> PageAsync<TRequest, TId>(
            TRequest request,
            ICursorCodec cursors,
            Expression<Func<T, TId>> idSelector,
            CancellationToken cancellationToken)
            where TRequest : IPagedRequest<TRequest, T>
            where TId : struct, IStronglyTypedId
        {
            // Validation has already refused a sort the request doesn't offer, so this one is known.
            SortOrder sort = SortOrder.Parse(request.Sort, TRequest.Sorts.DefaultSort);
            PageBySortColumn<T, TId> pageBySortColumn = new PageBySortColumn<T, TId>(query, request, sort, Paging.HashRequestFilters(request), cursors, idSelector, cancellationToken);

            return TRequest.Sorts.ColumnFor(sort.Field).ApplyColumnTo(pageBySortColumn);
        }

        /// <summary>
        /// Orders by the sort key, with the ID breaking ties, and selects the page after the request's cursor, one row
        /// more than the limit so the page knows whether another follows. The cursor is opaque to the client but names a
        /// row: this looks up that row's sort key, then seeks past it, so the cost doesn't grow with how far through the
        /// list the caller is. A cursor issued for another sort or other filters is <see cref="PagingErrors.InvalidCursor"/>.
        /// </summary>
        /// <param name="request">The list request.</param>
        /// <param name="sort">The sort to order by.</param>
        /// <param name="filter">The hash of the request's filters, from <see cref="Paging.HashRequestFilters"/>.</param>
        /// <param name="cursors">The codec that reads and writes cursors.</param>
        /// <param name="sortKey">A function to select the sort's column, which can't be nullable.</param>
        /// <param name="idSelector">A function to select the row's ID, which breaks ties.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        public async Task<Outcome<PageQuery<T>, PagingErrors.InvalidCursor>> PageAsync<TKey, TId>(
            IPagedRequest request,
            SortOrder sort,
            string filter,
            ICursorCodec cursors,
            Expression<Func<T, TKey>> sortKey,
            Expression<Func<T, TId>> idSelector,
            CancellationToken cancellationToken)
            where TId : struct, IStronglyTypedId
        {
            int limit = Paging.LimitOf(request.Limit);
            PageCursor next = new PageCursor(LastId: "", Sort: sort.ToString(), Filter: filter);

            IOrderedQueryable<T> ordered = sort.Descending
                ? query.OrderByDescending(sortKey).ThenByDescending(idSelector)
                : query.OrderBy(sortKey).ThenBy(idSelector);

            if (string.IsNullOrEmpty(request.Cursor))
                return new PageQuery<T>(ordered.Take(limit + 1), limit, next, cursors);

            (PageCursor cursor, PagingErrors.InvalidCursor? invalid) = cursors.Decode(request.Cursor);

            if (invalid is PagingErrors.InvalidCursor)
                return invalid;

            if (cursor.Sort != next.Sort || cursor.Filter != filter || ParseId<TId>(cursor.LastId) is not { } last)
                return new PagingErrors.InvalidCursor();

            ParameterExpression parameter = Expression.Parameter(typeof(T), "row");
            Expression id = Replace(idSelector, parameter);
            MemberExpression lastIdValue = Parameterized(last);

            // Soft delete is turned off so a row deleted between pages still works as a cursor. Every other filter
            // still applies, the tenant filter and the caller's own, so a cursor from another organization finds nothing.
            List<TKey> lastKeys = await query
                .IgnoreQueryFilters([QueryFilters.SoftDelete])
                .Where(Expression.Lambda<Func<T, bool>>(Expression.Equal(id, lastIdValue), parameter))
                .Select(sortKey)
                .Take(1)
                .ToListAsync(cancellationToken);

            if (lastKeys.Count == 0)
                return new PagingErrors.InvalidCursor();

            Expression key = Replace(sortKey, parameter);
            MemberExpression lastKeyValue = Parameterized(lastKeys[0]);

            BinaryExpression after = Expression.OrElse(
                IsAfter(key, lastKeyValue, sort.Descending),
                Expression.AndAlso(
                    Expression.Equal(key, lastKeyValue),
                    sort.Descending ? Expression.LessThan(id, lastIdValue) : Expression.GreaterThan(id, lastIdValue)));

            IQueryable<T> rows = ordered
                .Where(Expression.Lambda<Func<T, bool>>(after, parameter))
                .Take(limit + 1);

            return new PageQuery<T>(rows, limit, next, cursors);
        }
    }

    // Pages by the sort field's column, whose type only the SortKeys entry knows.
    private sealed class PageBySortColumn<T, TId>(
            IQueryable<T> query,
            IPagedRequest request,
            SortOrder sort,
            string filter,
            ICursorCodec cursors,
            Expression<Func<T, TId>> idSelector,
            CancellationToken cancellationToken
        ) : ISortColumnHandler<T, Task<Outcome<PageQuery<T>, PagingErrors.InvalidCursor>>>
        where T : class
        where TId : struct, IStronglyTypedId
    {
        public Task<Outcome<PageQuery<T>, PagingErrors.InvalidCursor>> HandleColumn<TKey>(Expression<Func<T, TKey>> column) =>
            query.PageAsync(
                request: request,
                sort: sort,
                filter: filter,
                cursors: cursors,
                sortKey: column,
                idSelector: idSelector,
                cancellationToken: cancellationToken);
    }

    // Every strongly typed ID has a TypeConverter from its hashid string; an unknown or non-canonical one is default.
    private static TId? ParseId<TId>(string value)
        where TId : struct, IStronglyTypedId
    {
        return System.ComponentModel.TypeDescriptor.GetConverter(typeof(TId)).ConvertFromInvariantString(value) is TId { HasValue: true } id
            ? id
            : null;
    }

    private static Expression IsAfter(Expression key, Expression lastKey, bool descending)
    {
        // Strings have no > operator in C#, but EF translates a string.Compare result to one in SQL.
        if (key.Type == typeof(string))
        {
            MethodInfo compare = typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!;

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
