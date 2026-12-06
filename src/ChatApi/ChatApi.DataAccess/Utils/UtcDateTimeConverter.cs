using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ChatApi.DataAccess.Utils;

/// <summary>
/// SQLite stores <see cref="DateTime"/> as text without a <see cref="DateTimeKind"/>.
/// All times in the gym database are UTC: convert on write and mark them as UTC on read.
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc),
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
