using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace VerticalSlice.Api;

/// <summary>Marks each time read from the database as UTC, the only kind the app stores.</summary>
/// <remarks>
/// SQL Server's datetime2, PostgreSQL's timestamp without time zone and SQLite's text keep no kind, so a time comes back
/// unspecified, and JSON writes it without its <c>Z</c>, as a local time. A time is written without a kind, which
/// PostgreSQL's timestamp without time zone requires.
/// </remarks>
internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    time => DateTime.SpecifyKind(time, DateTimeKind.Unspecified),
    time => DateTime.SpecifyKind(time, DateTimeKind.Utc));
