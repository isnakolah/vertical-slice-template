using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// A SQL Server <see cref="ApplicationDbContext"/> that never connects: each command is recorded and answered by
/// <see cref="Answer"/>. For counting the queries a piece of code sends, and reading the SQL it sends, offline.
/// </summary>
internal sealed class ScriptedSqlServer
{
    private readonly Recorder _recorder;

    public ScriptedSqlServer(ICurrentUserService user, Func<string, DataTable> answer)
    {
        _recorder = new Recorder(answer);
        Context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer("Server=unused")
                .AddInterceptors(_recorder)
                .Options,
            null!,
            null!,
            user);
    }

    public ApplicationDbContext Context { get; }

    /// <summary>The SQL of every command sent so far, in order.</summary>
    public IReadOnlyList<string> Commands => _recorder.Commands;

    /// <summary>A one-row, one-column result, such as an <c>Any()</c> gets.</summary>
    public static DataTable Scalar<T>(T value)
    {
        DataTable table = Empty<T>();
        table.Rows.Add(value);

        return table;
    }

    /// <summary>A result with one column and no rows.</summary>
    public static DataTable Empty<T>()
    {
        DataTable table = new DataTable();
        table.Columns.Add("value", typeof(T));

        return table;
    }

    private sealed class Recorder(Func<string, DataTable> answer) : DbCommandInterceptor, IDbConnectionInterceptor
    {
        public List<string> Commands { get; } = [];

        public InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            InterceptionResult.Suppress();

        public ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult.Suppress());

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
            InterceptionResult<DbDataReader>.SuppressWithResult(Answer(command));

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult<DbDataReader>.SuppressWithResult(Answer(command)));

        private DbDataReader Answer(DbCommand command)
        {
            Commands.Add(command.CommandText);

            return answer(command.CommandText).CreateDataReader();
        }
    }
}
